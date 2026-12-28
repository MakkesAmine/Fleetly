using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Rental;
using Fleetly.Domain;

namespace Fleetly.Api.Tests.Infrastructure;

/// <summary>An agency at work: an administrator at the desk, and the steps of a rental in one line each.</summary>
public abstract class OfficeTest(DatabaseServer server) : ApiTest(server)
{
    protected const string Office = "/api/office/jasmin";

    /// <summary>A valid drawing of 40 by 20 pixels.</summary>
    protected const string Drawing =
        "iVBORw0KGgoAAAANSUhEUgAAACgAAAAUCAYAAAD/Rn+7AAAANElEQVR42mNgGAXDHXBbu/1HxoPegYPOwYQcOOrgUQePOnjUwaMOHuEVxZCrekfBKBhsAACRKLkpP3ezjAAAAABJRU5ErkJggg==";

    protected static SignatureInput Paper { get; } = new(SignatureMethod.Paper, null);

    protected ApiClient Admin { get; private set; } = null!;

    protected static CustomerInput Sami { get; } = new("Sami T.", "sami@example.test", "+216 00 000 001", "4 rue du Lac", "Tunis",
        new(1988, 7, 12), "P-9876", new(2009, 2, 1));

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Admin = await Api.StaffAsync(Jasmin, MemberRole.Admin);
    }

    protected async Task<OfficeReservationDetail> BookAsync(Guid vehicle, DateTimeOffset from, DateTimeOffset to, CustomerInput? customer = null, long paid = 0) =>
        await Admin.PostAsync<OfficeReservationDetail>($"{Office}/reservations",
            new DeskBookingRequest(vehicle, from, to, "fr", null, customer ?? Sami, Cash(paid)), Guid.NewGuid());

    protected static PaymentInput? Cash(long amount) => amount == 0 ? null : new(amount, PaymentMethod.Cash);

    protected Task<OfficeReservationDetail> ReceiveAsync(Guid reservation, long amount, PaymentMethod method = PaymentMethod.Cash, Guid? key = null) =>
        Admin.PostAsync<OfficeReservationDetail>($"{Office}/reservations/{reservation}/payments", new PaymentInput(amount, method), key ?? Guid.NewGuid());

    /// <summary>The clock moves to nine o'clock tomorrow, and a car leaves for some days.</summary>
    protected async Task<OfficeReservationDetail> StartAsync(Guid vehicle, int days = 3, SignatureInput? signature = null)
    {
        var start = At(1, 9);
        var booked = await BookAsync(vehicle, start, start.AddDays(days));
        Api.Clock.Advance(start - Api.Clock.GetUtcNow());
        return await DepartAsync(booked.Reservation.Id, signature);
    }

    /// <summary>The papers of every driver, and the rest of the contract as the agency proposes it.</summary>
    protected async Task<OfficeReservationDetail> FillAsync(Guid reservation, string special = "")
    {
        var detail = await Admin.GetAsync<OfficeReservationDetail>($"{Office}/reservations/{reservation}");
        var form = detail.Contract!.Form;
        return await Admin.PutAsync<OfficeReservationDetail>($"{Office}/reservations/{reservation}/contract", new ContractFillRequest(
            detail.Customer.Phone, detail.Customer.Address, detail.Customer.City,
            [.. detail.Drivers.Select((driver, i) => new DriverIdentityInput(driver.Id, new(IdentityDocumentKind.NationalId, $"0000000{i}")))],
            new(form.PickupPlace, form.ReturnPlace, form.LocalAddress, form.DepositMethod, form.Equipment, special)));
    }

    protected async Task<OfficeReservationDetail> DepartAsync(Guid reservation, SignatureInput? signature = null, int km = 20_010)
    {
        var rest = (await FillAsync(reservation)).Account.BalanceMillimes; // paid with the keys
        return await Admin.PostAsync<OfficeReservationDetail>($"{Office}/reservations/{reservation}/departure",
            new DepartureRequest(km, 8, [], "", true, signature ?? Paper, Cash(rest)));
    }

    protected Task<ReturnResult> ReturnAsync(Guid reservation, int km = 20_500, int fuel = 8, IReadOnlyList<MarkInput>? marks = null, long kept = 0, string? reason = null, long paid = 0) =>
        Admin.PostAsync<ReturnResult>($"{Office}/reservations/{reservation}/return", new ReturnRequest(km, fuel, marks ?? [], "", kept, reason, Cash(paid)));

    protected Task<string> StatusOfAsync(Guid reservation) =>
        Database.OwnerScalarAsync<string>("SELECT status FROM fleetly.reservation WHERE id = $1", reservation);

    protected Task<Guid> VehicleOfAsync(Guid reservation) =>
        Database.OwnerScalarAsync<Guid>("SELECT vehicle_id FROM fleetly.reservation WHERE id = $1", reservation);
}
