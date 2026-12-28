using System.Net;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Modules.Schedule;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Fleetly.Api.Tests;

public abstract class StorefrontTest(DatabaseServer server) : ApiTest(server)
{
    protected static CustomerInput Lina { get; } = new("Lina M.", "lina@example.test", "+216 00 000 000", "12 rue des Oliviers", "Tunis",
        new(1995, 3, 2), "P-1234", new(2016, 5, 1));

    protected static string Wrong { get; } = Guid.NewGuid().ToString("N");

    protected static string[] LostTheRace { get; } = ["VEHICLE_TAKEN", "TRY_AGAIN"];

    protected static string Offers(DateTimeOffset from, DateTimeOffset to) =>
        $"/api/agencies/jasmin/offers?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";

    protected BookingRequest Booking(Guid vehicle, int day = 5, long total = 365_140, CustomerInput? customer = null) =>
        new(vehicle, At(day, 9), At(day + 3, 9), total, PaymentPlan.Half, PaymentWay.Transfer, "fr", customer ?? Lina);

    protected static Task<BookingCreated> BookAsync(ApiClient client, BookingRequest request) =>
        client.PostAsync<BookingCreated>("/api/agencies/jasmin/me/reservations", request, Guid.NewGuid());

    protected const string Desk = "/api/office/jasmin";

    private ApiClient? _staff;

    protected async Task<ApiClient> StaffAsync() => _staff ??= await Api.StaffAsync(Jasmin, MemberRole.Admin);

    /// <summary>The money is there: an employee records it.</summary>
    protected async Task<OfficeReservationDetail> PayAsync(Guid reservation, long amount, PaymentMethod method = PaymentMethod.Cash) =>
        await (await StaffAsync()).PostAsync<OfficeReservationDetail>($"{Desk}/reservations/{reservation}/payments", new PaymentInput(amount, method), Guid.NewGuid());

    protected Task<string> StatusOfAsync(Guid reservation) =>
        Database.OwnerScalarAsync<string>("SELECT status FROM fleetly.reservation WHERE id = $1", reservation);
}

public sealed class SearchTests(DatabaseServer server) : StorefrontTest(server)
{
    [Fact]
    public async Task The_search_shows_the_complete_price_before_any_booking()
    {
        var visitor = await Api.VisitorAsync();

        var result = await visitor.GetAsync<SearchResult>(Offers(At(5, 9), At(8, 9)));

        Assert.Equal(3, result.Offers.Count);
        Assert.All(result.Offers, offer => Assert.True(offer.Free));
        Assert.Equal(365_140, result.Offers[0].Price.TotalMillimes);
    }

    [Theory]
    [InlineData(5, 9, 8, 9, false)]   // the same dates
    [InlineData(7, 9, 9, 9, false)]   // overlaps the end
    [InlineData(8, 10, 10, 9, false)] // inside the two hours of preparation
    [InlineData(8, 11, 10, 9, true)]  // right after the preparation
    [InlineData(4, 9, 5, 7, true)]    // returned two hours before: the preparation fits
    [InlineData(4, 9, 5, 8, false)]   // returned one hour before: it does not
    public async Task A_booked_car_is_free_again_only_after_its_preparation(int fromDay, int fromHour, int toDay, int toHour, bool free)
    {
        var client = await Api.RegisterAsync("lina@example.test");
        await BookAsync(client, Booking(Jasmin.Vehicles[0]));

        var result = await client.GetAsync<SearchResult>(Offers(At(fromDay, fromHour), At(toDay, toHour)));

        var offer = result.Offers.Single(row => row.Id == Jasmin.Vehicles[0]);
        Assert.Equal(free, offer.Free);
        if (!free)
        {
            Assert.Equal(At(8, 11), offer.FreeFrom);
        }
    }

    [Fact]
    public async Task A_car_too_old_before_the_return_is_not_offered()
    {
        await Database.OwnerAsync("UPDATE fleetly.vehicle SET operation_ends_on = current_date + 7 WHERE id = $1", Jasmin.Vehicles[0]);
        var visitor = await Api.VisitorAsync();

        var result = await visitor.GetAsync<SearchResult>(Offers(At(5, 9), At(9, 9)));

        Assert.DoesNotContain(result.Offers, offer => offer.Id == Jasmin.Vehicles[0]);
    }

    [Theory]
    [InlineData(5, 9, 5, 9, "INVALID_PERIOD")]
    [InlineData(5, 9, 120, 9, "INVALID_PERIOD")]
    [InlineData(-1, 9, 3, 9, "DEPARTURE_OUT_OF_RANGE")]
    [InlineData(5, 3, 8, 9, "AGENCY_CLOSED")]
    public async Task An_impossible_period_is_explained(int fromDay, int fromHour, int toDay, int toHour, string code)
    {
        var visitor = await Api.VisitorAsync();

        Assert.Equal((422, code), await visitor.RefusalAsync(HttpMethod.Get, Offers(At(fromDay, fromHour), At(toDay, toHour))));
    }
}

public sealed class BookingTests(DatabaseServer server) : StorefrontTest(server)
{
    [Fact]
    public async Task The_same_click_sent_twice_books_once()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var key = Guid.NewGuid();
        const string url = "/api/agencies/jasmin/me/reservations";

        var first = await client.PostAsync<BookingCreated>(url, Booking(Jasmin.Vehicles[0]), key);
        var second = await client.PostAsync<BookingCreated>(url, Booking(Jasmin.Vehicles[0]), key);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal((422, "IDEMPOTENCY_REUSED"), await client.RefusalAsync(HttpMethod.Post, url, Booking(Jasmin.Vehicles[1]), key));
    }

    [Fact]
    public async Task Nothing_is_booked_when_the_price_moved_or_the_driver_is_too_young()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        const string url = "/api/agencies/jasmin/me/reservations";
        var young = Lina with { BirthDate = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-20) };
        var beginner = Lina with { LicenseIssuedOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-1) };

        Assert.Equal((409, "PRICE_CHANGED"), await client.RefusalAsync(HttpMethod.Post, url, Booking(Jasmin.Vehicles[0], total: 300_000), Guid.NewGuid()));
        Assert.Equal((422, "DRIVER_TOO_YOUNG"), await client.RefusalAsync(HttpMethod.Post, url, Booking(Jasmin.Vehicles[0], customer: young), Guid.NewGuid()));
        Assert.Equal((422, "LICENSE_TOO_RECENT"), await client.RefusalAsync(HttpMethod.Post, url, Booking(Jasmin.Vehicles[0], customer: beginner), Guid.NewGuid()));
        Assert.Equal((404, "NOT_FOUND"), await client.RefusalAsync(HttpMethod.Post, url, Booking(Guid.NewGuid()), Guid.NewGuid()));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.reservation"));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.vehicle_booking"));
    }

    [Fact]
    public async Task A_new_rate_does_not_touch_an_existing_booking()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0]));
        await Database.OwnerAsync("UPDATE fleetly.vehicle_class SET daily_rate_millimes = 200000");

        var detail = await client.GetAsync<CustomerReservationDetail>($"/api/agencies/jasmin/me/reservations/{booked.Id}");

        Assert.Equal(365_140, detail.Reservation.TotalMillimes);
        Assert.Equal(100_000, detail.Quote.Rates[0].DailyRateMillimes);
    }
}

public sealed class PaymentTests(DatabaseServer server) : StorefrontTest(server)
{
    private const string Mine = "/api/agencies/jasmin/me/reservations";

    private static Task<CustomerReservationDetail> DetailAsync(ApiClient client, Guid reservation) =>
        client.GetAsync<CustomerReservationDetail>($"{Mine}/{reservation}");

    private Task ExpireAsync() => Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.agency").ContinueWith(async _ =>
    {
        await using var scope = Api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ScheduledWork>().ExpireUnpaidAsync(TestContext.Current.CancellationToken);
    }, TaskScheduler.Default).Unwrap();

    [Fact]
    public async Task Half_by_transfer_confirms_the_booking_and_leaves_the_rest_for_the_departure()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0]));
        Assert.Equal(183_000, booked.AdvanceMillimes);
        var waiting = await DetailAsync(client, booked.Id);
        Assert.Equal((SampleAgency.Rib, "TN59" + SampleAgency.Rib), (waiting.Payment.Bank!.Rib, waiting.Payment.Bank.Iban));

        await client.PostAsync<string>($"{Mine}/{booked.Id}/transfer", new TransferRequest("VIR 42"));
        var office = await PayAsync(booked.Id, 183_000, PaymentMethod.BankTransfer);

        Assert.Equal((ReservationStatus.Confirmed, "VIR 42", 182_140),
            (office.Reservation.Status, office.Reservation.TransferReference, office.Account.BalanceMillimes));
        var detail = await DetailAsync(client, booked.Id);
        Assert.Null(detail.Payment.Bank); // nothing to pay by transfer any more
        Assert.Equal(183_000, Assert.Single(detail.Payments).AmountMillimes);
        var invoice = Assert.Single(detail.Documents);
        Assert.Equal($"F-{At(0, 12).Year}-00001", invoice.Number);
        Assert.Equal(365_140, invoice.TotalMillimes);
        using var pdf = await client.SendAsync(HttpMethod.Get, $"/api/agencies/jasmin/me/files/{invoice.FileId}");
        var bytes = await pdf.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal("%PDF"u8.ToArray(), bytes[..4]);
        Assert.Equal(invoice.Sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
    }

    [Fact]
    public async Task Less_than_the_advance_keeps_the_car_without_confirming()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0]));

        Assert.Equal(ReservationStatus.PendingPayment, (await PayAsync(booked.Id, 100_000)).Reservation.Status);
        Api.Clock.Advance(TimeSpan.FromHours(60)); // after the two days, before the departure
        await ExpireAsync();
        Assert.Equal("PendingPayment", await StatusOfAsync(booked.Id));

        Assert.Equal(ReservationStatus.Confirmed, (await PayAsync(booked.Id, 83_000)).Reservation.Status);
    }

    [Fact]
    public async Task The_agency_can_confirm_without_the_advance()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0]));

        var detail = await (await StaffAsync()).PostAsync<OfficeReservationDetail>($"{Desk}/reservations/{booked.Id}/confirmation");

        Assert.Equal((ReservationStatus.Confirmed, 365_140), (detail.Reservation.Status, detail.Account.BalanceMillimes));
    }

    [Fact]
    public async Task A_declared_transfer_gives_three_days_to_the_bank_and_proves_nothing()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0], day: 20));
        await client.PostAsync<string>($"{Mine}/{booked.Id}/transfer", new TransferRequest("VIR 42"));

        Api.Clock.Advance(TimeSpan.FromHours(70));
        await ExpireAsync();
        Assert.Equal("PendingPayment", await StatusOfAsync(booked.Id));
        var today = await (await StaffAsync()).GetAsync<TodayDto>($"{Desk}/today");
        Assert.Equal("VIR 42", Assert.Single(today.Unpaid).TransferReference);

        Api.Clock.Advance(TimeSpan.FromHours(3));
        await ExpireAsync();
        Assert.Equal("Expired", await StatusOfAsync(booked.Id));
        Assert.Contains((await DetailAsync(client, booked.Id)).Messages, message => message.Kind == CustomerMessageKind.Expired);
        Assert.Equal((422, "RESERVATION_STATUS"), await client.RefusalAsync(HttpMethod.Post, $"{Mine}/{booked.Id}/transfer", new TransferRequest("VIR 43")));
    }

    [Fact]
    public async Task Late_money_takes_the_car_back_if_it_is_still_free()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0]));
        Api.Clock.Advance(TimeSpan.FromHours(49));
        await ExpireAsync();
        Assert.Equal("Expired", await StatusOfAsync(booked.Id));

        await PayAsync(booked.Id, 183_000);

        Assert.Equal("Confirmed", await StatusOfAsync(booked.Id));
        Assert.Equal(1L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.vehicle_booking WHERE released_at IS NULL"));
    }

    [Fact]
    public async Task Late_money_for_a_car_already_taken_waits_to_be_given_back()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var request = Booking(Jasmin.Vehicles[0]);
        var booked = await BookAsync(client, request);
        Api.Clock.Advance(TimeSpan.FromHours(49));
        await BookAsync(await Api.RegisterAsync("next@example.test"), request); // the scheduled task did not run

        var late = await PayAsync(booked.Id, 183_000);

        Assert.Equal((ReservationStatus.Expired, -183_000), (late.Reservation.Status, late.Account.BalanceMillimes));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.invoice"));
        var staff = await StaffAsync();
        Assert.Equal(booked.Id, Assert.Single((await staff.GetAsync<PaymentMonth>($"{Desk}/payments")).ToRefund).ReservationId);
        Assert.Equal((409, "AMOUNT_TOO_HIGH"), await staff.RefusalAsync(HttpMethod.Post, $"{Desk}/reservations/{booked.Id}/refunds",
            new PaymentInput(183_001, PaymentMethod.Cash), Guid.NewGuid()));
        var settled = await staff.PostAsync<OfficeReservationDetail>($"{Desk}/reservations/{booked.Id}/refunds", new PaymentInput(183_000, PaymentMethod.Cash), Guid.NewGuid());
        Assert.Equal(0, settled.Account.BalanceMillimes);
    }

    [Fact]
    public async Task Money_and_the_deadline_at_the_same_moment_never_leave_a_firm_booking_without_a_car()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var staff = await StaffAsync();
        for (var round = 0; round < 10; round++)
        {
            var booked = await BookAsync(client, Booking(Jasmin.Vehicles[round % 3], day: 5 + (round * 3)));
            Api.Clock.Advance(TimeSpan.FromHours(49));

            await Task.WhenAll(ExpireAsync(), staff.PostAsync<OfficeReservationDetail>($"{Desk}/reservations/{booked.Id}/payments",
                new PaymentInput(183_000, PaymentMethod.Cash), Guid.NewGuid()));

            Assert.Equal("Confirmed", await StatusOfAsync(booked.Id));
            Assert.Equal(1L, await Database.OwnerScalarAsync<long>(
                "SELECT count(*) FROM fleetly.vehicle_booking WHERE released_at IS NULL AND reservation_id = $1", booked.Id));
        }
    }

    [Fact]
    public async Task Two_colleagues_and_a_double_click_never_take_more_than_the_price()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0]));
        var staff = await StaffAsync();
        var url = $"{Desk}/reservations/{booked.Id}/payments";
        var key = Guid.NewGuid();
        var input = new PaymentInput(183_000, PaymentMethod.Cash);

        var clicks = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => staff.SendAsync(HttpMethod.Post, url, input, key)));
        Assert.All(clicks, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        Assert.Equal(1L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.payment"));
        Assert.Equal((422, "IDEMPOTENCY_REUSED"), await staff.RefusalAsync(HttpMethod.Post, url, input with { AmountMillimes = 1_000 }, key));

        var rest = new PaymentInput(182_140, PaymentMethod.Card);
        var rivals = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => staff.SendAsync(HttpMethod.Post, url, rest, Guid.NewGuid())));

        Assert.Equal(1, rivals.Count(answer => answer.StatusCode == HttpStatusCode.OK));
        Assert.Equal(365_140, (long)await Database.OwnerScalarAsync<decimal>("SELECT sum(amount_millimes) FROM fleetly.payment"));
        Assert.Equal(1L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.invoice"));
    }

    [Fact]
    public async Task A_typing_mistake_is_corrected_by_the_opposite_line()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0]));
        var wrong = Assert.Single((await PayAsync(booked.Id, 365_000)).Payments);
        var staff = await StaffAsync();
        var url = $"{Desk}/payments/{wrong.Id}/correction";

        var detail = await staff.PostAsync<OfficeReservationDetail>(url, new CorrectionRequest("183 dinars, not 365"));

        Assert.Equal(365_140, detail.Account.BalanceMillimes);
        Assert.Equal([(true, PaymentDirection.In), (false, PaymentDirection.Out)], detail.Payments.Select(row => (row.Corrected, row.Direction)));
        Assert.Equal((409, "PAYMENT_CORRECTED"), await staff.RefusalAsync(HttpMethod.Post, url, new CorrectionRequest("Again")));
        Assert.Equal((409, "PAYMENT_CORRECTED"), await staff.RefusalAsync(HttpMethod.Post, $"{Desk}/payments/{detail.Payments[1].Id}/correction", new CorrectionRequest("Again")));
        Assert.Empty((await DetailAsync(client, booked.Id)).Payments); // stays between colleagues
        var month = await staff.GetAsync<PaymentMonth>($"{Desk}/payments");
        Assert.Equal((2, 0), (month.Items.Count, month.Totals.Count));
        Assert.Contains((await staff.GetAsync<JournalPage>($"{Desk}/journal")).Items, entry => entry.Action == "payment.corrected");
    }

    [Fact]
    public async Task An_unpaid_booking_out_of_time_does_not_block_the_next_customer()
    {
        var first = await Api.RegisterAsync("first@example.test");
        var request = Booking(Jasmin.Vehicles[0]);
        var booked = await BookAsync(first, request);
        Api.Clock.Advance(TimeSpan.FromHours(49));

        await BookAsync(await Api.RegisterAsync("second@example.test"), request); // the scheduled task did not run

        Assert.Equal("Expired", await StatusOfAsync(booked.Id));
    }

    [Fact]
    public async Task One_account_cannot_hold_the_whole_fleet()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        await BookAsync(client, Booking(Jasmin.Vehicles[0]));
        await BookAsync(client, Booking(Jasmin.Vehicles[1]));

        Assert.Equal((409, "TOO_MANY_UNPAID"), await client.RefusalAsync(HttpMethod.Post, Mine, Booking(Jasmin.Vehicles[2]), Guid.NewGuid()));
    }

    [Fact]
    public async Task The_bank_account_is_checked_journaled_and_can_be_removed()
    {
        var staff = await StaffAsync();
        Assert.Equal((422, "INVALID_RIB"), await staff.RefusalAsync(HttpMethod.Put, $"{Desk}/bank", new BankRequest("Bank", "Holder", "99000000000000000114")));
        var bank = await staff.PutAsync<BankDto>($"{Desk}/bank", new BankRequest("Bank", "Holder", "99 000 0000000000002 10"));
        Assert.Equal("TN5999000000000000000210", bank.Iban);
        var entry = (await staff.GetAsync<JournalPage>($"{Desk}/journal")).Items.First(row => row.Action == "settings.bank");
        Assert.Equal("… 0210", entry.Details["account"]);

        using var removed = await staff.SendAsync(HttpMethod.Delete, $"{Desk}/bank");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var client = await Api.RegisterAsync("lina@example.test");
        Assert.False((await client.GetAsync<AgencyProfile>("/api/agencies/jasmin")).AcceptsTransfer);
        Assert.Equal((409, "TRANSFER_UNAVAILABLE"), await client.RefusalAsync(HttpMethod.Post, Mine, Booking(Jasmin.Vehicles[0]), Guid.NewGuid()));
        await BookAsync(client, Booking(Jasmin.Vehicles[0]) with { PaymentWay = PaymentWay.OnSite });
    }
}

public sealed class CancellationTests(DatabaseServer server) : StorefrontTest(server)
{
    [Theory]
    [InlineData(5, 365_140, 365_140)] // more than 48 hours before: everything
    [InlineData(5, 183_000, 183_000)]
    [InlineData(1, 365_140, 257_040)] // 70 % of the rental, the levy, and their VAT
    [InlineData(1, 183_000, 74_900)]  // the same share is kept, whatever was paid
    public async Task Cancelling_gives_back_what_the_policy_says(int day, long paid, long expected)
    {
        var client = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(client, Booking(Jasmin.Vehicles[0], day));
        await PayAsync(booked.Id, paid);
        var url = $"/api/agencies/jasmin/me/reservations/{booked.Id}";
        var announced = (await client.GetAsync<CustomerReservationDetail>(url)).RefundIfCancelledMillimes;

        var refund = await client.PostAsync<long>($"{url}/cancellation");

        Assert.Equal(expected, refund);
        Assert.Equal(expected, announced);
        Assert.Equal(-expected, (await (await StaffAsync()).GetAsync<OfficeReservationDetail>($"{Desk}/reservations/{booked.Id}")).Account.BalanceMillimes);
        var detail = await client.GetAsync<CustomerReservationDetail>(url);
        Assert.Equal(["Invoice", "CreditNote"], detail.Documents.Select(document => document.Kind));
        Assert.Equal((422, "RESERVATION_STATUS"), await client.RefusalAsync(HttpMethod.Post, $"{url}/cancellation"));
        await BookAsync(client, Booking(Jasmin.Vehicles[0], day)); // the car is free again
    }
}

public sealed class AccessTests(DatabaseServer server) : StorefrontTest(server)
{
    [Fact]
    public async Task A_customer_cannot_reach_anything_of_another_customer()
    {
        var lina = await Api.RegisterAsync("lina@example.test");
        var booked = await BookAsync(lina, Booking(Jasmin.Vehicles[0]));
        await PayAsync(booked.Id, 183_000);
        var file = (await lina.GetAsync<CustomerReservationDetail>($"/api/agencies/jasmin/me/reservations/{booked.Id}")).Documents[0].FileId;
        var paul = await Api.RegisterAsync("paul@example.test");
        await BookAsync(paul, Booking(Jasmin.Vehicles[1]));

        const string mine = "/api/agencies/jasmin/me";
        Assert.Equal(404, (await paul.RefusalAsync(HttpMethod.Get, $"{mine}/reservations/{booked.Id}")).Status);
        Assert.Equal(404, (await paul.RefusalAsync(HttpMethod.Get, $"{mine}/files/{file}")).Status);
        Assert.Equal(404, (await paul.RefusalAsync(HttpMethod.Post, $"{mine}/reservations/{booked.Id}/cancellation")).Status);
        Assert.Equal(404, (await paul.RefusalAsync(HttpMethod.Post, $"{mine}/reservations/{booked.Id}/transfer", new TransferRequest("VIR"))).Status);
        Assert.Equal(404, (await paul.RefusalAsync(HttpMethod.Post, $"{Desk}/reservations/{booked.Id}/payments", new PaymentInput(1_000, PaymentMethod.Cash), Guid.NewGuid())).Status);
        Assert.Equal(404, (await paul.RefusalAsync(HttpMethod.Get, $"{Desk}/payments")).Status);
        Assert.Single(await paul.GetAsync<List<CustomerReservation>>($"{mine}/reservations"));
        Assert.Equal("Confirmed", await StatusOfAsync(booked.Id));
    }

    [Fact]
    public async Task A_change_without_the_antiforgery_token_is_refused()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        client.Http.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");

        Assert.Equal((400, "ANTIFORGERY"), await client.RefusalAsync(HttpMethod.Post, "/api/agencies/jasmin/me/reservations", Booking(Jasmin.Vehicles[0]), Guid.NewGuid()));
        Assert.Equal((400, "ANTIFORGERY"), await client.RefusalAsync(HttpMethod.Delete, "/api/session"));
    }

    [Fact]
    public async Task Signing_in_does_not_tell_whether_the_address_exists()
    {
        await Api.RegisterAsync("lina@example.test");
        var visitor = await Api.VisitorAsync();

        Assert.Equal((401, "WRONG_CREDENTIALS"), await visitor.RefusalAsync(HttpMethod.Post, "/api/session", new { email = "lina@example.test", password = Wrong }));
        Assert.Equal((401, "WRONG_CREDENTIALS"), await visitor.RefusalAsync(HttpMethod.Post, "/api/session", new { email = "nobody@example.test", password = Wrong }));
        Assert.Equal(401, (await visitor.RefusalAsync(HttpMethod.Get, "/api/agencies/jasmin/me/reservations")).Status);
    }

    [Fact]
    public async Task Eight_wrong_passwords_lock_the_account_for_a_while()
    {
        await Api.RegisterAsync("lina@example.test");
        var visitor = await Api.VisitorAsync();
        for (var i = 0; i < 8; i++)
        {
            await visitor.RefusalAsync(HttpMethod.Post, "/api/session", new { email = "lina@example.test", password = Wrong });
        }

        var good = new { email = "lina@example.test", password = TestApi.Password };
        Assert.Equal((429, "ACCOUNT_LOCKED"), await visitor.RefusalAsync(HttpMethod.Post, "/api/session", good));
        await Database.OwnerAsync("UPDATE fleetly.app_user SET lockout_end = now() - interval '1 second'");
        await visitor.PostAsync<Fleetly.Api.Modules.Accounts.SessionDto>("/api/session", good);
    }
}

public sealed class RaceTests(DatabaseServer server) : StorefrontTest(server)
{
    [Fact]
    public async Task Ten_customers_want_the_same_car_and_one_gets_it_fifty_times_in_a_row()
    {
        var clients = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Api.RegisterAsync($"c{i}@example.test")));

        for (var round = 0; round < 50; round++)
        {
            var request = Booking(Jasmin.Vehicles[round % 3], day: 5 + round / 3 * 5);
            var answers = await Task.WhenAll(clients.Select(client =>
                client.SendAsync(HttpMethod.Post, "/api/agencies/jasmin/me/reservations", request, Guid.NewGuid())));

            Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.OK));
            foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.OK))
            {
                Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
                Assert.Contains(ApiClient.Code(await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)), LostTheRace);
            }

            // Paid or not, the car stays held: let this round expire so that nobody reaches the limit of unpaid bookings.
            await Database.OwnerAsync("UPDATE fleetly.reservation SET status = 'Confirmed'");
        }

        Assert.Equal(50L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.reservation"));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("""
            SELECT count(*) FROM fleetly.vehicle_booking a JOIN fleetly.vehicle_booking b
              ON a.vehicle_id = b.vehicle_id AND a.id < b.id AND a.period && b.period
            """));
    }
}
