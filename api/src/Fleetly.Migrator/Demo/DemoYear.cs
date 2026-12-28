using System.Diagnostics;
using System.Security.Claims;
using Fleetly.Api;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Modules.Schedule;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace Fleetly.Migrator.Demo;

/// <summary>The time of the story being replayed. Each agency lives at its own pace.</summary>
internal sealed class DemoClock : TimeProvider
{
    private readonly AsyncLocal<DateTimeOffset?> _now = new();

    public DateTimeOffset? Now
    {
        set => _now.Value = value;
    }

    public override DateTimeOffset GetUtcNow() => _now.Value ?? base.GetUtcNow();
}

/// <summary>
/// One year of synthetic activity, written by the services of the application with a clock that moves: contracts,
/// invoices, numbers and calendars are therefore as consistent as if people had done the work.
/// </summary>
internal static class DemoYear
{
    public const string CustomerEmail = "lina@example.test";

    public static async Task<bool> ExistsAsync(NpgsqlDataSource owner, CancellationToken ct)
    {
        await using var command = owner.CreateCommand("SELECT EXISTS (SELECT 1 FROM fleetly.agency)");
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }

    public static async Task<string> WriteAsync(
        NpgsqlDataSource owner, string applicationConnection, string password, DateTimeOffset now, CancellationToken ct, int? historyDays = null)
    {
        var watch = Stopwatch.StartNew();
        var clock = new DemoClock();
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Schedule:Enabled"] = "false", ["Messages:Enabled"] = "false" });
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<TimeProvider>(clock);
        // Thousands of small transactions: no need to wait for the disk after each one.
        builder.Services.AddNpgsqlDataSource(new NpgsqlConnectionStringBuilder(applicationConnection) { Options = "-c synchronous_commit=off" }.ConnectionString);
        builder.Services.AddFleetly(builder.Configuration);
        await using var app = builder.Build();

        var lina = await AddUserAsync(app.Services, new AppUser
        {
            Email = CustomerEmail,
            NormalizedEmail = "",
            FullName = "Lina Mansour",
            Phone = "+216 00 000 100",
            Address = "8 rue du Lac",
            City = "Tunis",
            BirthDate = new(1994, 3, 12),
            CreatedAt = now.AddDays(-200),
        }, password);
        DemoAgency[] agencies = historyDays is { } days
            ? [DemoAgencies.Jasmin with { HistoryDays = days }]
            : [DemoAgencies.Jasmin, DemoAgencies.Corail, DemoAgencies.Ribat];
        var stories = agencies.Select(agency => new DemoReplay(app.Services, clock, agency, now)).ToList();
        foreach (var story in stories)
        {
            await story.OpenAsync(owner, password, lina, ct);
        }

        await Task.WhenAll(stories.Select(story => Task.Run(() => story.PlayAsync(ct), ct)));
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ScheduledWork>().RemindAsync(ct);
        }

        await using var tidy = owner.CreateCommand("VACUUM (ANALYZE)");
        await tidy.ExecuteNonQueryAsync(ct);
        return $"{string.Join(", ", stories.Select(story => $"{story.Name}: {story.Written} actions"))} in {watch.Elapsed.TotalSeconds:0} s.";
    }

    public static async Task<AppUser> AddUserAsync(IServiceProvider services, AppUser user, string password)
    {
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        user.EmailConfirmedAt = user.CreatedAt;
        var result = await users.CreateAsync(user, password);
        return result.Succeeded ? user : throw new InvalidOperationException($"{user.Email}: {string.Join(", ", result.Errors.Select(error => error.Code))}");
    }
}

internal sealed record DemoCustomer(Guid? User, Guid? Customer, CustomerInput Input, IdentityInput Document, string LocalAddress, string Locale);

internal sealed class DemoReplay(IServiceProvider services, DemoClock clock, DemoAgency story, DateTimeOffset now)
{
    private const int CustomerCount = 210;
    private readonly Random _random = new(7 + story.Plate);
    private readonly Random _money = new(5 + story.Plate);
    private readonly List<DemoCustomer> _customers = [];
    private readonly Dictionary<int, Guid> _blocks = [];
    private Agency _agency = null!;
    private AppUser[] _team = [];
    private List<Vehicle> _cars = [];
    private DemoPlan _plan = null!;

    public string Name => story.Name;
    public int Written { get; private set; }

    // ------------------------------------------------------------ the agency as it was on the first day

    public async Task OpenAsync(NpgsqlDataSource owner, string password, AppUser lina, CancellationToken ct)
    {
        _agency = new Agency
        {
            Slug = story.Slug,
            Name = story.Name,
            LegalName = story.LegalName,
            Address = story.Address,
            City = story.City,
            TaxId = $"000000{story.Plate}X/A/M/000",
            Phone = $"+216 00 000 00{story.Plate}",
            Email = $"contact@{story.Slug}.example",
            CreatedAt = now.AddDays(-story.HistoryDays - 1),
            Demo = true,
        };
        var zone = _agency.Zone();
        LegalRuleBook rules;
        await using (var scope = services.CreateAsyncScope())
        {
            rules = new LegalRuleBook(await scope.ServiceProvider.GetRequiredService<FleetlyDb>().LegalRules.ToListAsync(ct));
        }

        var today = _agency.LocalDay(now);
        var classes = story.Classes.ToDictionary(row => row.Name, row => new VehicleClass
        {
            AgencyId = _agency.Id,
            Name = row.Name,
            Category = row.Class.Category,
            Rank = row.Class.Rank,
            DailyRateMillimes = row.Rate,
            DepositMillimes = row.Class.DepositMillimes,
            MinDriverAge = row.Class.MinDriverAge,
            MinLicenseYears = row.Class.MinLicenseYears,
        });
        _cars = [.. story.Cars.Select((car, i) =>
        {
            var model = DemoAgencies.Models[car.Model];
            var registered = today.AddMonths(-car.Age).AddDays(-(i * 5 % 27));
            return new Vehicle
            {
                AgencyId = _agency.Id, ClassId = classes[model.Class].Id, Name = model.Name, PhotoKey = model.Key, ModelYear = registered.Year, Plate = $"{story.Plate:000} TU {car.Number.PadLeft(4, '0')}",
                Body = model.Body, Paint = model.Paint, Fuel = car.Fuel, Gearbox = car.Gearbox, Seats = model.Seats,
                FiscalPower = model.Power, FirstRegisteredOn = registered, EnteredOn = registered.AddDays(20 + (i % 30)),
                OperationEndsOn = VehicleLife.OperationEnds(model.Power, registered, rules, today),
            };
        })];
        _plan = new DemoPlan(story, _cars, now, zone);
        _plan.Build();
        for (var i = 0; i < _cars.Count; i++)
        {
            _cars[i].OdometerKm = _plan.Beginnings[i].Km;
        }

        _team = new AppUser[story.Team.Count];
        for (var i = 0; i < _team.Length; i++)
        {
            var person = story.Team[i];
            _team[i] = await DemoYear.AddUserAsync(services, new AppUser
            {
                Email = $"{person.Mailbox}@{story.Slug}.example",
                NormalizedEmail = "",
                FullName = person.Name,
                Phone = $"+216 00 {story.Plate}10 {i + 1:000}",
                Address = person.Address,
                City = story.City,
                BirthDate = person.Born,
                CreatedAt = _agency.CreatedAt,
            }, password);
        }

        await OpenAgencyAsync(owner, ct);
        _agency.AcceptsTransfer = true;
        ImagineCustomers(lina);

        clock.Now = _agency.CreatedAt;
        await InSessionAsync(async (provider, db) =>
        {
            db.AddRange(classes.Values);
            await db.SaveChangesAsync(ct);
            db.AddRange(_cars);
            await db.SaveChangesAsync(ct);
            db.Add(new AgencyBank { AgencyId = _agency.Id, BankName = "Banque de démonstration", Holder = _agency.LegalName, Rib = story.Rib, UpdatedAt = _agency.CreatedAt });
            db.Add(new TermsVersion { AgencyId = _agency.Id, Version = 1, BodyFr = DefaultTerms.French, BodyEn = DefaultTerms.English, CreatedAt = _agency.CreatedAt });
            AddSeasons(db, classes, today);
            for (var i = 0; i < _cars.Count; i++)
            {
                db.AddRange(_plan.Beginnings[i].Plans);
                db.AddRange(_plan.Beginnings[i].Papers.Select(paper => Document(_cars[i], paper, _agency.CreatedAt)));
            }

            await db.SaveChangesAsync(ct);
        }, system: true, ct);
        clock.Now = null;
    }

    private async Task OpenAgencyAsync(NpgsqlDataSource owner, CancellationToken ct)
    {
        // Written by the owner: the application itself cannot mark an agency as a demonstration one.
        await using var connection = await owner.OpenConnectionAsync(ct);
        await using var batch = new NpgsqlBatch(connection);
        batch.BatchCommands.Add(new("""
            INSERT INTO fleetly.agency (id, slug, name, legal_name, address, city, tax_id, phone, email, created_at, accepts_transfer, demo)
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, true, true)
            """)
        {
            Parameters =
            {
                new() { Value = _agency.Id }, new() { Value = _agency.Slug }, new() { Value = _agency.Name }, new() { Value = _agency.LegalName },
                new() { Value = _agency.Address }, new() { Value = _agency.City }, new() { Value = _agency.TaxId }, new() { Value = _agency.Phone },
                new() { Value = _agency.Email }, new() { Value = _agency.CreatedAt },
            },
        });
        foreach (var (user, person) in _team.Zip(story.Team))
        {
            batch.BatchCommands.Add(new("""
                INSERT INTO fleetly.agency_member (agency_id, user_id, role, display_name, email, created_at, job_title) VALUES ($1, $2, $3, $4, $5, $6, $7)
                """)
            {
                Parameters =
                {
                    new() { Value = _agency.Id }, new() { Value = user.Id }, new() { Value = person.Role.ToString() }, new() { Value = user.FullName },
                    new() { Value = user.Email }, new() { Value = _agency.CreatedAt }, new() { Value = person.Job },
                },
            });
        }

        if (story.Zone is { } corners)
        {
            batch.BatchCommands.Add(new("INSERT INTO fleetly.geofence (agency_id, name, area) VALUES ($1, 'Tunisie', public.ST_GeomFromText($2, 4326))")
            {
                Parameters =
                {
                    new() { Value = _agency.Id },
                    new()
                    {
                        Value = $"POLYGON(({string.Join(", ", corners.Append(corners[0]).Select(corner => FormattableString.Invariant($"{corner[0]} {corner[1]}")))}))",
                        NpgsqlDbType = NpgsqlDbType.Text,
                    },
                },
            });
        }

        await batch.ExecuteNonQueryAsync(ct);
    }

    private void AddSeasons(FleetlyDb db, Dictionary<string, VehicleClass> classes, DateOnly today)
    {
        foreach (var row in classes.Values)
        {
            foreach (var year in new[] { today.Year, today.Year + 1 })
            {
                db.Add(Rule("Haute saison", new(year, 7, 1), new(year, 8, 31), 127, 1.3m, 2));
                db.Add(Rule("Fêtes de fin d'année", new(year, 12, 22), new(year + 1, 1, 3), 127, 1.15m, 2));
                db.Add(Rule("Basse saison", new(year, 11, 1), new(year + 1, 3, 15), 127, 0.88m, 1));
            }

            PricingRule Rule(string name, DateOnly from, DateOnly to, int weekdays, decimal factor, int priority) => new()
            {
                AgencyId = _agency.Id,
                ClassId = row.Id,
                Name = name,
                StartsOn = from,
                EndsOn = to,
                Weekdays = weekdays,
                Priority = priority,
                DailyRateMillimes = (long)(row.DailyRateMillimes * factor / 5000) * 5000,
            };
        }
    }

    private void ImagineCustomers(AppUser lina)
    {
        _customers.Add(new(lina.Id, null, new CustomerInput(lina.FullName, lina.Email, lina.Phone, lina.Address, lina.City, lina.BirthDate!.Value, "00/100100", new(2014, 6, 2)),
            new(IdentityDocumentKind.NationalId, "00000100"), "", "fr"));
        for (var i = 1; i < CustomerCount; i++)
        {
            var birth = new DateOnly(1962, 1, 1).AddDays(_random.Next(365 * 34));
            var number = i + (story.Plate * 1000);
            var traveller = _random.Next(100) < 26 ? DemoAgencies.Travellers[_random.Next(DemoAgencies.Travellers.Length)] : default;
            var name = traveller.Name ?? $"{Any(DemoAgencies.FirstNames)} {Any(DemoAgencies.FamilyNames)}";
            _customers.Add(new(null, null, new CustomerInput(name, $"client{story.Plate}{i:000}@example.test", $"+216 00 {story.Plate}00 {i:000}",
                    $"{_random.Next(1, 120)} {(traveller.Name is null ? Any(DemoAgencies.Streets) : "rue de la Gare")}", traveller.Town ?? Any(DemoAgencies.Towns), birth,
                    traveller.Name is null ? $"00/{200_000 + number}" : $"X{700_000 + number}", birth.AddYears(20).AddDays(_random.Next(900))),
                traveller.Name is null ? new(IdentityDocumentKind.NationalId, $"0000{number:0000}") : new(IdentityDocumentKind.Passport, $"X00{number:00000}"),
                traveller.Name is null ? "" : $"Résidence de la Plage, chambre {_random.Next(101, 420)}, {story.City}",
                traveller.Name is null ? "fr" : _random.Next(100) < 45 ? "fr" : "en"));
        }

        foreach (var stay in _plan.Stays)
        {
            stay.Customer = _random.Next(1, CustomerCount);
        }

        if (story.Plate == 0)
        {
            // The customer account of the demo: two rentals done, one with a supplement, and one to come.
            foreach (var stay in _plan.Stays.Where(row => row.BackAt < now.AddDays(-20) && row.CancelledAt is null && row.Fuel < 8).TakeLast(1)
                         .Concat(_plan.Stays.Where(row => row.BackAt < now.AddDays(-60) && row.CancelledAt is null && row.Fuel == 8).TakeLast(1))
                         .Concat(_plan.Stays.Where(row => row.StartsAt > now.AddDays(3) && row.CancelledAt is null).OrderBy(row => row.StartsAt).Take(1)))
            {
                (stay.Customer, stay.Online) = (0, true);
            }
        }
    }

    // ------------------------------------------------------------ one step after the other

    public async Task PlayAsync(CancellationToken ct)
    {
        foreach (var next in _plan.Happenings)
        {
            clock.Now = next.At;
            try
            {
                await PlayAsync(next, ct);
                Written++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidOperationException($"{story.Name}, {next.At:u}, {next.Step} of {(next.Car < 0 ? "-" : _cars[next.Car].Name)}: {exception.Message}", exception);
            }
        }

        clock.Now = null;
    }

    private Task PlayAsync(Happening next, CancellationToken ct) => next.Step switch
    {
        Step.Book => BookAsync(next.Stay!, ct),
        Step.Declare or Step.Pay when next.Stay is not { Online: true } => Task.CompletedTask, // paid at the desk, on the spot
        Step.Declare => InSessionAsync(async (provider, db) =>
        {
            var reservation = await provider.GetRequiredService<ReservationService>().LockAsync(next.Stay!.Id, ct);
            reservation.DeclareTransfer(TransferNumber(), next.At, ReservationService.Latest(_agency, reservation));
        }, true, ct),
        Step.Pay => InSessionAsync(async (provider, db) =>
        {
            var reservation = await db.Reservations.SingleAsync(row => row.Id == next.Stay!.Id, ct);
            await provider.GetRequiredService<PaymentService>().ReceiveAsync(_agency, reservation.Id, reservation.PaymentWay == PaymentWay.Transfer
                ? new PaymentInput(reservation.AdvanceMillimes, PaymentMethod.BankTransfer, reservation.TransferReference!)
                : new PaymentInput(reservation.AdvanceMillimes, _money.Next(3) == 0 ? PaymentMethod.Card : PaymentMethod.Cash), Guid.CreateVersion7(), ct);
        }, false, ct),
        Step.Refund => InSessionAsync(async (provider, db) =>
        {
            var back = -(await db.AccountAsync(next.Stay!.Id, ct)).BalanceMillimes;
            if (back > 0)
            {
                await provider.GetRequiredService<PaymentService>().RefundAsync(next.Stay.Id,
                    new PaymentInput(back, next.Stay.Online ? PaymentMethod.BankTransfer : PaymentMethod.Cash, next.Stay.Online ? TransferNumber() : ""), Guid.CreateVersion7(), ct);
            }
        }, false, ct),
        Step.Cancel => InSessionAsync(async (provider, db) =>
        {
            var reservations = provider.GetRequiredService<ReservationService>();
            await reservations.CancelAsync(_agency, await reservations.LockAsync(next.Stay!.Id, ct), "customer", byAgency: false, ct);
        }, next.Stay!.Online, ct),
        Step.Depart => InSessionAsync(async (provider, db) =>
        {
            await FillContractAsync(next.Stay!, provider, db, ct);
            await provider.GetRequiredService<RentalService>().DepartAsync(_agency, next.Stay!.Id,
                new DepartureRequest(next.Stay.DepartureKm, 8, [], "", true, Signature(), await RestAsync(next.Stay, 0, db, ct)), ct);
        }, false, ct),
        Step.Extend => InSessionAsync(async (provider, db) =>
        {
            var rentals = provider.GetRequiredService<RentalService>();
            var price = (await rentals.PreviewExtensionAsync(_agency, next.Stay!.Id, next.Stay.ExtendedTo!.Value, ct)).Price?.TotalMillimes ?? 0;
            await rentals.ExtendAsync(_agency, next.Stay.Id, new ExtensionRequest(next.Stay.ExtendedTo.Value, price, Signature(),
                await RestAsync(next.Stay, price, db, ct)), ct);
        }, false, ct),
        Step.Return => ReturnAsync(next.Stay!, ct),
        Step.Paper => InSessionAsync(async (_, db) =>
        {
            var car = _cars[next.Car];
            await db.VehicleDocuments.Where(row => row.VehicleId == car.Id && row.Kind == next.Paper!.Kind && row.SupersededAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.SupersededAt, next.At), ct);
            db.Add(Document(car, next.Paper!, next.At));
            if (next.Paper!.Kind is VehicleDocumentKind.Insurance or VehicleDocumentKind.RoadTax)
            {
                var insurance = next.Paper.Kind == VehicleDocumentKind.Insurance;
                db.Add(Cost(next, insurance ? ExpenseCategory.Insurance : ExpenseCategory.Tax, insurance ? 1_450_000 : 65_000L * car.FiscalPower / 5, ""));
            }
        }, false, ct),
        Step.Workshop => InSessionAsync(async (_, db) =>
        {
            var car = _cars[next.Car];
            var block = new VehicleBooking
            {
                AgencyId = _agency.Id,
                VehicleId = car.Id,
                Kind = next.Stay is null ? BookingKind.Maintenance : BookingKind.Damage,
                StartsAt = next.From!.Value,
                EndsAt = next.Until!.Value,
                Title = next.Text,
                CreatedAt = next.At,
            };
            db.Add(block);
            await db.SaveChangesAsync(ct);
            if (next.Stay?.DamageCase is { } id)
            {
                var damage = await db.DamageCases.AsTracking().SingleAsync(row => row.Id == id, ct);
                damage.BookingId = block.Id;
                damage.EstimateMillimes = 300_000;
                damage.StartRepair();
            }
        }, false, ct),
        Step.Serviced => InSessionAsync((_, db) => ServiceAsync(next, db, ct), false, ct),
        Step.Repaired => InSessionAsync(async (_, db) =>
        {
            var damage = await db.DamageCases.AsTracking().SingleAsync(row => row.Id == next.Stay!.DamageCase, ct);
            damage.Close(next.Amount, next.At);
            await db.DamageMarks.Where(row => row.DamageCaseId == damage.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.RepairedAt, next.At), ct);
            db.Add(Cost(next, ExpenseCategory.Repair, next.Amount, story.Garages[^1], damage: damage.Id));
        }, false, ct),
        _ => InSessionAsync((_, db) =>
        {
            db.Add(Cost(next, next.Category!.Value, next.Amount, next.Text));
            return Task.CompletedTask;
        }, false, ct),
    };

    private async Task BookAsync(Stay stay, CancellationToken ct)
    {
        var person = _customers[stay.Customer];
        var car = _cars[stay.Car];
        if (!stay.Online)
        {
            await InSessionAsync(async (provider, _) =>
            {
                var reservation = await provider.GetRequiredService<BookingService>().BookAtDeskAsync(_agency, _team[1].Id, Guid.CreateVersion7(), car.Id,
                    stay.StartsAt, stay.EndsAt, person.Locale, person.Input, person.Customer, payment: null, ct);
                if (stay.Plan == PaymentPlan.Full || _money.Next(4) > 0)
                {
                    var amount = Advance.Of(stay.Plan, reservation.TotalMillimes);
                    await provider.GetRequiredService<PaymentService>().ReceiveAsync(_agency, reservation.Id,
                        new PaymentInput(amount, _money.Next(100) < 60 ? PaymentMethod.Cash : PaymentMethod.Card), Guid.CreateVersion7(), ct);
                }

                stay.Id = reservation.Id;
                _customers[stay.Customer] = person with { Customer = reservation.CustomerId };
            }, false, ct);
            return;
        }

        var user = person.User ?? await AddVisitorAsync(person.Input, person.Customer, ct);
        await InSessionAsync(async (provider, db) =>
        {
            var catalog = await provider.GetRequiredService<Api.Modules.Storefront.CatalogCache>().GetAsync(provider.GetRequiredService<TenantSession>(), db, ct);
            var taxes = (await provider.GetRequiredService<AgencyDirectory>().LegalRulesAsync(ct)).TaxesOn(_agency.LocalDay(clock.GetUtcNow()));
            var total = Api.Modules.Storefront.Quoting.Quote(_agency, catalog.Vehicles.Single(row => row.Id == car.Id).Class, stay.StartsAt, stay.EndsAt, taxes).TotalMillimes;
            var booked = await provider.GetRequiredService<BookingService>().BookOnlineAsync(_agency, user, Guid.CreateVersion7(),
                new BookingRequest(car.Id, stay.StartsAt, stay.EndsAt, total, stay.Plan, stay.Way, person.Locale, person.Input), ct);
            stay.Id = booked.Id;
            var customer = await db.Reservations.Where(row => row.Id == booked.Id).Select(row => row.CustomerId).SingleAsync(ct);
            _customers[stay.Customer] = person with { User = user, Customer = customer };
        }, true, ct);
    }

    /// <summary>What the customer owes today, paid with what people usually have on them.</summary>
    private async Task<PaymentInput?> RestAsync(Stay stay, long more, FleetlyDb db, CancellationToken ct)
    {
        var amount = (await db.AccountAsync(stay.Id, ct)).BalanceMillimes + more;
        return amount <= 0 ? null : new PaymentInput(amount, _money.Next(100) switch { < 52 => PaymentMethod.Cash, < 90 => PaymentMethod.Card, _ => PaymentMethod.Cheque });
    }

    private string TransferNumber() => $"VIR {_money.Next(100_000, 999_999)}";

    /// <summary>An account that nobody can open: its password is not a password.</summary>
    private async Task<Guid> AddVisitorAsync(CustomerInput input, Guid? customer, CancellationToken ct)
    {
        var user = new AppUser
        {
            Email = input.Email,
            NormalizedEmail = input.Email.ToUpperInvariant(),
            FullName = input.FullName,
            PasswordHash = "-",
            SecurityStamp = "-",
            CreatedAt = clock.GetUtcNow(),
            EmailConfirmedAt = clock.GetUtcNow()
        };
        await InSessionAsync(async (_, db) =>
        {
            db.Add(user);
            await db.SaveChangesAsync(ct);
            if (customer is { } id)
            {
                await db.Customers.Where(row => row.Id == id).ExecuteUpdateAsync(set => set.SetProperty(row => row.UserId, user.Id), ct);
            }
        }, true, ct);
        return user.Id;
    }

    /// <summary>What the employee writes with the customer at the desk, the airport or the hotel.</summary>
    private async Task FillContractAsync(Stay stay, IServiceProvider provider, FleetlyDb db, CancellationToken ct)
    {
        var person = _customers[stay.Customer];
        var usual = ContractForm.Default(_agency, _cars[stay.Car].Fuel);
        var pickup = _random.Next(100) < 38 ? Any(story.Places) : usual.PickupPlace;
        var driver = await db.Drivers.Where(row => row.ReservationId == stay.Id && row.IsMain).Select(row => row.Id).SingleAsync(ct);
        await provider.GetRequiredService<ContractService>().FillAsync(stay.Id, new ContractFillRequest(person.Input.Phone, person.Input.Address, person.Input.City,
            [new(driver, person.Document)],
            new(pickup, _random.Next(100) < 80 ? pickup : usual.ReturnPlace, person.LocalAddress,
                _random.Next(100) switch { < 58 => DepositMethod.Card, < 82 => DepositMethod.Cash, _ => DepositMethod.Cheque },
                _random.Next(100) < 9 ? [.. usual.Equipment, CarEquipment.ChildSeat] : usual.Equipment, "")), ct);
    }

    private string Any(string[] choices) => choices[_random.Next(choices.Length)];

    private Task ReturnAsync(Stay stay, CancellationToken ct) => InSessionAsync(async (provider, db) =>
    {
        IReadOnlyList<MarkInput> marks = [];
        long kept = 0;
        if (stay.Damaged)
        {
            var (zone, x, y) = new[] { (CarZone.DoorsLeft, 0.46, 0.17), (CarZone.FrontRight, 0.8, 0.77), (CarZone.RearLeft, 0.12, 0.24), (CarZone.Trunk, 0.12, 0.5) }[_random.Next(4)];
            marks = [new MarkInput((DamageKind)_random.Next(3), zone, x, y, null)];
            kept = _random.Next(5, 25) * 10_000L;
        }

        var rentals = provider.GetRequiredService<RentalService>();
        var bill = (await rentals.PreviewReturnAsync(_agency, stay.Id, stay.ReturnKm, stay.Fuel, ct)).Bill.TotalMillimes;
        // Now and then somebody leaves in a hurry and pays the supplement a few days later.
        var later = bill > 0 && stay.BackAt > now.AddDays(-12) && _money.Next(3) == 0;
        var result = await rentals.ReturnAsync(_agency, stay.Id, new ReturnRequest(stay.ReturnKm, stay.Fuel, marks, "", kept,
            stay.Damaged ? "Dégât constaté au retour" : null, later ? null : await RestAsync(stay, bill, db, ct)), ct);
        stay.DamageCase = result.DamageCaseId;
    }, false, ct);

    private async Task ServiceAsync(Happening next, FleetlyDb db, CancellationToken ct)
    {
        var car = _cars[next.Car];
        var day = _agency.LocalDay(next.At);
        MaintenanceLog? first = null;
        foreach (var plan in await db.MaintenancePlans.AsTracking().Where(row => row.VehicleId == car.Id && next.Tasks!.Contains(row.Task)).ToListAsync(ct))
        {
            (plan.LastKm, plan.LastDoneOn) = (next.Km, day);
            var log = new MaintenanceLog
            {
                AgencyId = _agency.Id,
                VehicleId = car.Id,
                Task = plan.Task.ToString(),
                DoneOn = day,
                OdometerKm = next.Km,
                CostMillimes = first is null ? next.Amount : 0,
                Garage = story.Garages[0],
                CreatedAt = next.At,
            };
            first ??= log;
            db.Add(log);
        }

        await db.SaveChangesAsync(ct);
        db.Add(Cost(next, ExpenseCategory.Maintenance, next.Amount, string.Join(", ", next.Tasks!), log: first!.Id));
    }

    // ------------------------------------------------------------ shared steps

    /// <summary>Same door as the application: one transaction, and the rights of the person who acts.</summary>
    private async Task InSessionAsync(Func<IServiceProvider, FleetlyDb, Task> work, bool system, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var session = provider.GetRequiredService<TenantSession>();
        var db = provider.GetRequiredService<FleetlyDb>();
        if (system)
        {
            await session.OpenSystemAsync(_agency.Id, ct);
        }
        else
        {
            var person = _team[_random.Next(100) < 25 ? 0 : _random.Next(1, _team.Length)];
            await session.OpenStaffAsync(_agency.Id, person.Id, ct);
            provider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.GivenName, person.FullName)], "demo")),
            };
        }

        await work(provider, db);
        await db.SaveChangesAsync(ct);
        await session.CommitAsync(ct);
    }

    private SignatureInput Signature()
    {
        if (_random.Next(10) == 0)
        {
            return new(SignatureMethod.Paper, null);
        }

        using var stream = typeof(DemoReplay).Assembly.GetManifestResourceStream($"signature-{_random.Next(1, 4)}.png")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return new(SignatureMethod.Screen, Convert.ToBase64String(bytes.ToArray()));
    }

    private VehicleDocument Document(Vehicle car, Paper paper, DateTimeOffset at) => new()
    {
        AgencyId = _agency.Id,
        VehicleId = car.Id,
        Kind = paper.Kind,
        IssuedOn = paper.IssuedOn,
        ExpiresOn = paper.ExpiresOn,
        CreatedAt = at,
        Reference = $"{paper.Kind.ToString()[..3].ToUpperInvariant()}-{paper.IssuedOn:yyMM}-{car.Plate[^4..]}",
    };

    private Expense Cost(Happening next, ExpenseCategory category, long amount, string note, Guid? log = null, Guid? damage = null) => new()
    {
        AgencyId = _agency.Id,
        VehicleId = next.Car < 0 ? null : _cars[next.Car].Id,
        MaintenanceLogId = log,
        DamageCaseId = damage,
        Category = category,
        AmountMillimes = amount,
        SpentOn = _agency.LocalDay(next.At),
        Note = note,
        CreatedBy = _team[0].Id,
        CreatedAt = next.At,
    };
}
