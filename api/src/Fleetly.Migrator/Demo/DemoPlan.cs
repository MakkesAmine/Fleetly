using Fleetly.Domain;
using Fleetly.Domain.Fleet;

namespace Fleetly.Migrator.Demo;

internal enum Step { Paper, Book, Declare, Pay, Cancel, Refund, Depart, Extend, Return, Workshop, Serviced, Repaired, Expense }

internal sealed record Paper(VehicleDocumentKind Kind, DateOnly IssuedOn, DateOnly ExpiresOn);

/// <summary>One rental as it will happen. The people of the agency discover it step by step, like in real life.</summary>
internal sealed class Stay
{
    public required int Car { get; init; }
    public required DateTimeOffset BookedAt { get; init; }
    public required DateTimeOffset StartsAt { get; init; }
    public required DateTimeOffset EndsAt { get; init; }
    public DateTimeOffset? CancelledAt { get; init; }
    public DateTimeOffset? ExtendedTo { get; init; }
    public DateTimeOffset BackAt { get; init; }
    public int DepartureKm { get; init; }
    public int ReturnKm { get; init; }
    public int Fuel { get; init; } = 8;
    public bool Damaged { get; init; }
    public bool Online { get; set; }
    public int Customer { get; set; }
    /// <summary>Online: when the transfer is announced, and when the agency sees it on its account.</summary>
    public DateTimeOffset? DeclaredAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public PaymentPlan Plan { get; init; }
    public PaymentWay Way { get; init; }
    public Guid Id { get; set; }
    public Guid? DamageCase { get; set; }
}

internal sealed record Happening(DateTimeOffset At, Step Step, int Car, Stay? Stay = null, Paper? Paper = null,
    DateTimeOffset? From = null, DateTimeOffset? Until = null, IReadOnlyList<MaintenanceTask>? Tasks = null, int Km = 0, long Amount = 0, ExpenseCategory? Category = null, string Text = "");

/// <summary>
/// The life of each car, drawn with a fixed seed: rentals, workshop, papers. Nothing is written here; the replay then
/// goes through the same services as the application, which refuse whatever breaks a rule.
/// </summary>
internal sealed class DemoPlan(DemoAgency agency, IReadOnlyList<Vehicle> cars, DateTimeOffset now, TimeZoneInfo zone)
{
    private static readonly double[] Starts = [8, 8.5, 9, 9, 9.5, 10, 10, 11, 12, 14, 14, 15, 16, 17, 18];
    private readonly Random _random = new(20_260_120 + agency.Plate);
    private readonly Random _money = new(94 + agency.Plate);
    private readonly DateOnly _first = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-agency.HistoryDays);

    public List<Happening> Happenings { get; } = [];
    public List<Stay> Stays { get; } = [];
    public Dictionary<int, (int Km, List<Paper> Papers, List<MaintenancePlan> Plans)> Beginnings { get; } = [];

    public DateOnly FirstDay => _first;

    public void Build()
    {
        for (var car = 0; car < cars.Count; car++)
        {
            Live(car);
        }

        foreach (var (category, amount, day, text) in new[]
        {
            (ExpenseCategory.Rent, agency.Rent, 1, "Local et parking"), (ExpenseCategory.Salaries, agency.Salaries, 28, "Équipe"),
            (ExpenseCategory.Financing, cars.Count * 950_000L, 5, "Financement des voitures"),
            (ExpenseCategory.Cleaning, 620_000L, 15, "Lavage du mois"), (ExpenseCategory.Fuel, 480_000L, 20, "Pleins et déplacements"),
        })
        {
            for (var month = new DateOnly(_first.Year, _first.Month, 1); At(month, 0) < now; month = month.AddMonths(1))
            {
                var at = At(month.AddDays(day - 1), 12);
                if (at > At(_first, 0) && at < now)
                {
                    Happenings.Add(new(at, Step.Expense, -1, Category: category, Text: text,
                        Amount: category is ExpenseCategory.Rent or ExpenseCategory.Salaries or ExpenseCategory.Financing ? amount : (long)(amount * (0.8 + (_random.NextDouble() * 0.5)) / 1000) * 1000));
                }
            }
        }

        Happenings.RemoveAll(row => row.At > now);
        Happenings.Sort((a, b) => a.At.CompareTo(b.At));
    }

    private void Live(int index)
    {
        var car = cars[index];
        var kmPerDay = agency.Classes.Single(row => row.Name == DemoAgencies.Models[agency.Cars[index].Model].Class).KmPerDay;
        var from = car.EnteredOn > _first ? car.EnteredOn : _first;
        var km = 60 + Math.Max(0, from.DayNumber - car.EnteredOn.DayNumber) * kmPerDay * 6 / 10;
        // Serviced at a different moment for each car: they must not all need oil on the same day.
        var plans = MaintenanceRules.DefaultPlan(car, 0, car.EnteredOn).ToList();
        foreach (var plan in plans)
        {
            if (plan.EveryKm is { } every)
            {
                plan.LastKm = Math.Max(0, km - (int)(km % every * _random.NextDouble()));
            }

            if (plan.EveryMonths is { } months)
            {
                while (plan.LastDoneOn.AddMonths(months) <= from)
                {
                    plan.LastDoneOn = plan.LastDoneOn.AddMonths(months);
                }
            }
        }

        var papers = Papers(car, from, forgetful: index % 9 == 4);
        Beginnings[index] = (km, [.. papers.Where(paper => paper.IssuedOn <= from).GroupBy(paper => paper.Kind).Select(group => group.Last())],
            [.. plans.Select(plan => new MaintenancePlan
            {
                AgencyId = plan.AgencyId, VehicleId = plan.VehicleId, Task = plan.Task, EveryKm = plan.EveryKm, EveryMonths = plan.EveryMonths,
                LastKm = plan.LastKm, LastDoneOn = plan.LastDoneOn,
            })]);
        foreach (var paper in papers.Where(paper => paper.IssuedOn > from))
        {
            Happenings.Add(new(At(paper.IssuedOn, 8), Step.Paper, index, Paper: paper));
        }

        var cursor = At(from, 8);
        var horizon = now.AddDays(50);
        while (cursor < horizon)
        {
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(cursor, zone).DateTime);
            var demand = Demand(day) * agency.Demand;
            var gap = _random.NextDouble() < demand ? _random.Next(0, 3) : _random.Next(2, 7 + (int)(9 * (1 - demand)));
            if (cursor > now)
            {
                gap += _random.Next(1, 7 + ((int)(cursor - now).TotalDays / 4)); // the further away, the emptier the calendar
            }

            var hour = Starts[_random.Next(Starts.Length)];
            var start = At(day.AddDays(gap), hour);
            if (start < cursor)
            {
                start = At(day.AddDays(gap + 1), hour);
            }

            // Mostly a few days; now and then somebody keeps the car for a month or more.
            var days = _random.Next(100) switch { < 3 => _random.Next(24, 58), < 14 => _random.Next(1, 3), < 55 => _random.Next(3, 5), < 86 => _random.Next(5, 8), _ => _random.Next(8, 15) };
            var end = start.AddDays(days).AddHours(-_random.Next(0, 3));
            var endLocal = TimeZoneInfo.ConvertTime(end, zone).TimeOfDay;
            if (endLocal < TimeSpan.FromHours(7) || endLocal > TimeSpan.FromHours(20))
            {
                end = start.AddDays(days);
            }

            if (DateOnly.FromDateTime(end.UtcDateTime).AddDays(4) >= car.OperationEndsOn)
            {
                break; // too old to be rented any longer
            }

            if (start > now.AddDays(3) && index % 5 == 2)
            {
                break; // one car in five has nothing planned: somebody may want it for three months
            }

            var known = papers.Where(paper => At(paper.IssuedOn, 8) <= start).GroupBy(paper => paper.Kind).Min(group => group.Max(paper => paper.ExpiresOn));
            if (start < now && known <= DateOnly.FromDateTime(end.UtcDateTime).AddDays(2))
            {
                cursor = cursor.AddDays(1);
                continue;
            }

            cursor = Rent(index, start, end, days, kmPerDay, ref km);
            if (cursor < now.AddDays(2))
            {
                cursor = Service(index, car, plans, km, cursor);
            }
        }
    }

    private DateTimeOffset Rent(int index, DateTimeOffset start, DateTimeOffset end, int days, int kmPerDay, ref int km)
    {
        var booked = start.AddHours(-_random.Next(3, 24 * 21));
        if (booked < At(_first, 7))
        {
            booked = At(_first, 7).AddMinutes(_random.Next(30));
        }

        if (booked >= now)
        {
            booked = now.AddHours(-_random.Next(1, 130)).AddMinutes(-_random.Next(60));
        }

        var fate = _random.Next(100);
        var online = _random.Next(100) < 62;
        if (fate < 7 && start - booked > TimeSpan.FromHours(6))
        {
            var cancelled = booked + ((start - booked) * (0.2 + (_random.NextDouble() * 0.75)));
            var lost = new Stay
            {
                Car = index,
                BookedAt = booked,
                StartsAt = start,
                EndsAt = end,
                CancelledAt = cancelled,
                Online = online,
                Plan = _money.Next(100) < 64 ? PaymentPlan.Half : PaymentPlan.Full,
                Way = PaymentWay.Transfer,
            };
            Stays.Add(lost);
            Happenings.Add(new(booked, Step.Book, index, lost));
            PayAdvance(index, lost, cancelled);
            Happenings.Add(new(cancelled, Step.Cancel, index, lost));
            Happenings.Add(new(cancelled.AddHours(_money.Next(20, 70)), Step.Refund, index, lost));
            return end.AddHours(3); // nobody took the days back
        }

        var extended = fate is >= 7 and < 11 && days < 7 ? end.AddDays(_random.Next(1, 3)) : (DateTimeOffset?)null;
        var planned = extended ?? end;
        var back = fate is >= 11 and < 16 ? planned.AddMinutes(_random.Next(60, 200)) : planned.AddMinutes(-_random.Next(0, 70));
        var driven = (int)((planned - start).TotalDays * kmPerDay * (0.6 + (_random.NextDouble() * 0.8)));
        var stay = new Stay
        {
            Car = index,
            BookedAt = booked,
            StartsAt = start,
            EndsAt = end,
            ExtendedTo = extended,
            BackAt = back,
            Online = online,
            DepartureKm = km + _random.Next(1, 6),
            ReturnKm = km + 6 + driven,
            Plan = _money.Next(100) < 64 ? PaymentPlan.Half : PaymentPlan.Full,
            Way = _money.Next(100) < 78 ? PaymentWay.Transfer : PaymentWay.OnSite,
            Fuel = _random.Next(100) switch { < 84 => 8, < 94 => 7, _ => 5 },
            Damaged = fate is >= 16 and < 20 || (index % 8 == 3 && back < now.AddHours(-20) && back > now.AddDays(-7)),
        };
        Stays.Add(stay);
        Happenings.Add(new(booked, Step.Book, index, stay));
        PayAdvance(index, stay, start);
        Happenings.Add(new(start.AddMinutes(_random.Next(0, 16)), Step.Depart, index, stay));
        if (extended is not null)
        {
            Happenings.Add(new(end.AddHours(-_random.Next(4, 20)), Step.Extend, index, stay));
        }

        Happenings.Add(new(back, Step.Return, index, stay));
        km = stay.ReturnKm;
        var free = back.AddHours(4);
        if (stay.Damaged)
        {
            var morning = At(DateOnly.FromDateTime(free.UtcDateTime).AddDays(1), 8);
            // The most recent ones are still being repaired.
            free = back < now && back > now.AddDays(-7) ? At(DateOnly.FromDateTime(now.UtcDateTime).AddDays(2), 17) : morning.AddDays(2).AddHours(9);
            Happenings.Add(new(back.AddMinutes(20), Step.Workshop, index, stay, From: morning, Until: free, Text: "Carrosserie"));
            Happenings.Add(new(free, Step.Repaired, index, stay, Amount: _random.Next(12, 60) * 10_000L));
        }

        return free;
    }

    /// <summary>The money comes a few hours or a day and a half after the booking, always before the car is needed.</summary>
    private void PayAdvance(int index, Stay stay, DateTimeOffset before)
    {
        var time = TimeSpan.FromHours(2 + (_money.NextDouble() * 38));
        var longest = (before - stay.BookedAt) * 0.8;
        var paid = stay.BookedAt + (time < longest ? time : longest);
        stay.PaidAt = paid;
        Happenings.Add(new(paid, Step.Pay, index, stay));
        if (stay.Way == PaymentWay.Transfer)
        {
            stay.DeclaredAt = stay.BookedAt + ((paid - stay.BookedAt) * 0.35);
            Happenings.Add(new(stay.DeclaredAt.Value, Step.Declare, index, stay));
        }
    }

    private DateTimeOffset Service(int index, Vehicle car, List<MaintenancePlan> plans, int km, DateTimeOffset cursor)
    {
        var day = DateOnly.FromDateTime(cursor.UtcDateTime).AddDays(1);
        // Three cars out of four are looked after before the deadline; the others appear in the workshop's list.
        var due = plans.Where(plan => MaintenanceRules.Due(plan, km, day).Level is var level
            && (level == DueLevel.Overdue || (level == DueLevel.Soon && _random.Next(4) > 0))).ToList();
        if (due.Count == 0 || (At(day, 8) > now.AddDays(-4) && index % 4 != 0))
        {
            return cursor;
        }

        var starts = At(day, 8);
        var ends = At(day, 17);
        foreach (var plan in due)
        {
            (plan.LastKm, plan.LastDoneOn) = (km, day);
        }

        var tasks = due.Select(plan => plan.Task).ToList();
        Happenings.Add(new(starts.AddHours(-10), Step.Workshop, index, From: starts, Until: ends, Tasks: tasks, Km: km, Text: "Entretien"));
        Happenings.Add(new(ends.AddMinutes(-20), Step.Serviced, index, Tasks: tasks, Km: km, Amount: tasks.Sum(Cost)));
        return ends;
    }

    private long Cost(MaintenanceTask task) => (task switch
    {
        MaintenanceTask.Tyres => 1_150,
        MaintenanceTask.TimingBelt => 780,
        MaintenanceTask.BrakePads => 240,
        MaintenanceTask.EngineOil => 185,
        MaintenanceTask.GearboxOil => 320,
        MaintenanceTask.SparkPlugs => 160,
        MaintenanceTask.BatteryCheck => 90,
        _ => 70,
    } + _random.Next(0, 30)) * 1000L;

    /// <summary>Four papers, renewed twenty days ahead, except for a few forgetful cases that the reminders must catch.</summary>
    private List<Paper> Papers(Vehicle car, DateOnly from, bool forgetful)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var papers = new List<Paper> { new(VehicleDocumentKind.OperatingCard, car.EnteredOn, car.OperationEndsOn) };
        Chain(VehicleDocumentKind.Insurance, car.EnteredOn, 12, 12);
        Chain(VehicleDocumentKind.RoadTax, car.EnteredOn.AddDays(-9), 12, 12);
        Chain(VehicleDocumentKind.TechnicalInspection, car.FirstRegisteredOn, 12, 6);
        return papers;

        void Chain(VehicleDocumentKind kind, DateOnly issued, int firstMonths, int nextMonths)
        {
            var expires = issued.AddMonths(firstMonths);
            while (true)
            {
                if (expires > from)
                {
                    papers.Add(new(kind, issued, expires));
                }

                var renewal = expires.AddDays(-20);
                if (renewal > today || (forgetful && expires > today))
                {
                    break;
                }

                (issued, expires) = (renewal < from && expires > from ? from.AddDays(1) : renewal, expires.AddMonths(nextMonths));
            }
        }
    }

    private static double Demand(DateOnly day) => day.Month switch
    {
        7 or 8 => 0.92,
        6 or 9 => 0.78,
        12 when day.Day > 14 => 0.8,
        3 or 4 or 5 => 0.66,
        10 => 0.6,
        _ => 0.5,
    };

    private DateTimeOffset At(DateOnly day, double hour)
    {
        var local = day.ToDateTime(TimeOnly.MinValue).AddHours(hour);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
