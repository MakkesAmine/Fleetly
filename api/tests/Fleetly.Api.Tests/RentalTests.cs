using System.Net;
using System.Net.Http.Headers;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;

namespace Fleetly.Api.Tests;

/// <summary>From the keys to the return, with the papers, the signature, the deposit and the bills.</summary>
public sealed class RentalTests(DatabaseServer server) : OfficeTest(server)
{
    private Guid Car => Jasmin.Vehicles[0];

    private Task<(int Status, string Code)> DepartRefusedAsync(Guid id, DepartureRequest request) =>
        Admin.RefusalAsync(HttpMethod.Post, $"{Office}/reservations/{id}/departure", request);

    [Fact]
    public async Task A_rental_goes_from_the_signature_to_the_closing()
    {
        var running = await StartAsync(Car, signature: new SignatureInput(SignatureMethod.Screen, Drawing));

        Assert.Equal(ReservationStatus.InProgress, running.Reservation.Status);
        Assert.Equal(ContractStatus.Signed, running.Contract!.Status);
        Assert.StartsWith("C-", running.Contract.Number, StringComparison.Ordinal);
        Assert.Equal(64, running.Contract.ContentSha256!.Length);
        Assert.Equal(DepositStatus.Held, running.Deposit!.Status);

        Api.Clock.Advance(TimeSpan.FromDays(3));
        var result = await ReturnAsync(running.Reservation.Id);

        Assert.Null(result.InvoiceNumber);
        Assert.Equal((0, 500_000), (result.LeftToPayMillimes, result.DepositBackMillimes));
        var closed = await Admin.GetAsync<OfficeReservationDetail>($"{Office}/reservations/{running.Reservation.Id}");
        Assert.Equal((ReservationStatus.Completed, ContractStatus.Closed, DepositStatus.Released),
            (closed.Reservation.Status, closed.Contract!.Status, closed.Deposit!.Status));
        Assert.Equal(20_500, closed.VehicleOdometerKm);
        Assert.Equal((409, "RESERVATION_STATUS"), await Admin.RefusalAsync(HttpMethod.Post, $"{Office}/reservations/{running.Reservation.Id}/return",
            new ReturnRequest(20_600, 8, [], "", 0, null)));
    }

    [Fact]
    public async Task The_keys_stay_at_the_agency_while_something_is_missing()
    {
        var start = At(1, 9);
        var booked = (await BookAsync(Car, start, start.AddDays(3))).Reservation.Id;
        var good = new DepartureRequest(20_010, 8, [], "", true, Paper, Cash(365_140));

        Api.Clock.Advance(start.AddHours(-10) - Api.Clock.GetUtcNow());
        Assert.Equal((422, "NOT_THE_DAY"), await DepartRefusedAsync(booked, good));
        Api.Clock.Advance(start - Api.Clock.GetUtcNow());
        Assert.Equal((422, "DEPOSIT_MISSING"), await DepartRefusedAsync(booked, good with { DepositTaken = false }));
        Assert.Equal((422, "IDENTITY_MISSING"), await DepartRefusedAsync(booked, good));
        await FillAsync(booked);
        Assert.Equal((409, "BALANCE_DUE"), await DepartRefusedAsync(booked, good with { Payment = Cash(365_139) }));
        Assert.Equal((409, "BALANCE_DUE"), await DepartRefusedAsync(booked, good with { Payment = null }));
        Assert.Equal((409, "AMOUNT_TOO_HIGH"), await DepartRefusedAsync(booked, good with { Payment = Cash(365_141) }));
        Assert.Equal((422, "ODOMETER_BACKWARDS"), await DepartRefusedAsync(booked, good with { OdometerKm = 19_999 }));
        Assert.Equal((422, "SIGNATURE_MISSING"), await DepartRefusedAsync(booked, good with { Signature = new(SignatureMethod.Screen, null) }));
        Assert.Equal((422, "SIGNATURE_UNREADABLE"), await DepartRefusedAsync(booked, good with
        {
            Signature = new(SignatureMethod.Screen, Convert.ToBase64String(new byte[200])),
        }));
        await Database.OwnerAsync("UPDATE fleetly.vehicle_document SET expires_on = current_date + 2 WHERE vehicle_id = $1 AND kind = 'TechnicalInspection'", Car);
        Assert.Equal((409, "PAPERS_EXPIRED"), await DepartRefusedAsync(booked, good));

        Assert.Equal("Confirmed", await StatusOfAsync(booked));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.handover"));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.payment")); // refused with the keys
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.document_file WHERE kind = 'Signature'"));
    }

    [Fact]
    public async Task Late_with_less_fuel_and_a_scratch()
    {
        var running = await StartAsync(Car);
        Api.Clock.Advance(TimeSpan.FromDays(3) + TimeSpan.FromHours(3));
        var url = $"{Office}/reservations/{running.Reservation.Id}/return";

        var preview = await Admin.GetAsync<ReturnPreview>($"{url}?odometerKm=20400&fuelEighths=6");
        Assert.Equal((1, 2, 390), (preview.LateDays, preview.MissingFuelEighths, preview.KmDriven));
        // One late day 100, two eighths of fuel 36, the levy 2, VAT 19 %, the stamp 1
        Assert.Equal(136_000 + 2_000 + 26_220 + 1_000, preview.Bill.TotalMillimes);

        var scratch = new MarkInput(DamageKind.Scratch, CarZone.DoorsLeft, 0.2, 0.5, null);
        Assert.Equal((422, "DEPOSIT_REASON"), await Admin.RefusalAsync(HttpMethod.Post, url, new ReturnRequest(20_400, 6, [scratch], "", 150_000, " ")));
        Assert.Equal((422, "DEPOSIT_EXCEEDED"), await Admin.RefusalAsync(HttpMethod.Post, url, new ReturnRequest(20_400, 6, [scratch], "", 500_001, "Scratch")));
        var result = await ReturnAsync(running.Reservation.Id, 20_400, 6, [scratch], 150_000, "Left door scratched", paid: 100_000);

        Assert.Equal(preview.Bill.TotalMillimes, result.SupplementMillimes);
        Assert.Equal(preview.Bill.TotalMillimes - 100_000, result.LeftToPayMillimes);
        Assert.Equal(0, (await ReceiveAsync(running.Reservation.Id, result.LeftToPayMillimes)).Account.BalanceMillimes); // paid a few days later
        Assert.Equal(350_000, result.DepositBackMillimes);
        var workshop = await Admin.GetAsync<WorkshopDto>($"{Office}/workshop");
        var damage = Assert.Single(workshop.Damages);
        Assert.Equal(result.DamageCaseId, damage.Id);
        Assert.Equal(150_000, damage.ChargedMillimes);

        await Admin.PostAsync<string>($"{Office}/damages/{damage.Id}/closing", new DamageClose(180_000, "Garage"));
        var car = await Admin.GetAsync<VehicleDetail>($"{Office}/vehicles/{Car}");
        Assert.Empty(car.Marks);
        Assert.Equal(180_000, car.Money!.CostMillimes);
    }

    [Fact]
    public async Task An_extension_is_priced_signed_and_invoiced()
    {
        var running = await StartAsync(Car);
        var url = $"{Office}/reservations/{running.Reservation.Id}/extension";
        var newEnd = running.Reservation.EndsAt.AddDays(2);

        var preview = await Admin.GetAsync<ExtensionPreview>($"{url}?newEnd={Uri.EscapeDataString(newEnd.ToString("O"))}");
        Assert.True(preview.CarIsFree);
        Assert.Equal((2, 243_760), (preview.ExtraDays, preview.Price!.TotalMillimes)); // (200 + 4) x 1.19 + 1
        Assert.Equal((409, "PRICE_CHANGED"), await Admin.RefusalAsync(HttpMethod.Post, url, new ExtensionRequest(newEnd, 1, Paper)));

        var extended = await Admin.PostAsync<OfficeReservationDetail>(url, new ExtensionRequest(newEnd, 243_760, Paper, Cash(243_760)));

        Assert.Equal(0, extended.Account.BalanceMillimes);
        Assert.Equal(newEnd, extended.Reservation.EndsAt);
        Assert.Equal(["Contract", "Amendment", "Invoice", "Invoice"], extended.Documents.Select(row => row.Kind));
        Assert.EndsWith("/1", extended.Documents[1].Number, StringComparison.Ordinal);
        Api.Clock.Advance(TimeSpan.FromDays(5));
        Assert.Equal(0, (await ReturnAsync(running.Reservation.Id)).SupplementMillimes); // on time for the new date
    }

    [Fact]
    public async Task An_extension_never_takes_the_car_of_the_next_customer()
    {
        var running = await StartAsync(Car);
        await BookAsync(Car, At(4, 9), At(6, 9));
        var newEnd = running.Reservation.EndsAt.AddDays(2);
        var url = $"{Office}/reservations/{running.Reservation.Id}/extension";

        Assert.False((await Admin.GetAsync<ExtensionPreview>($"{url}?newEnd={Uri.EscapeDataString(newEnd.ToString("O"))}")).CarIsFree);
        Assert.Equal((409, "VEHICLE_TAKEN"), await Admin.RefusalAsync(HttpMethod.Post, url, new ExtensionRequest(newEnd, 243_760, Paper)));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.contract_amendment"));
    }

    [Fact]
    public async Task A_driver_joins_the_draft_freely_and_a_signed_contract_by_amendment()
    {
        var start = At(1, 9);
        var booked = (await BookAsync(Car, start, start.AddDays(3))).Reservation.Id;
        var url = $"{Office}/reservations/{booked}/drivers";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var mona = new DriverInput("Mona T.", new(1990, 1, 1), "P-1", new(2012, 1, 1));

        Assert.Equal((422, "DRIVER_TOO_YOUNG"), await Admin.RefusalAsync(HttpMethod.Post, url, new AddDriverRequest(mona with { BirthDate = today.AddYears(-19) }, null)));
        Assert.Equal(2, (await Admin.PostAsync<OfficeReservationDetail>(url, new AddDriverRequest(mona, null))).Drivers.Count);
        Api.Clock.Advance(start - Api.Clock.GetUtcNow());
        await DepartAsync(booked);

        Assert.Equal((422, "SIGNATURE_MISSING"), await Admin.RefusalAsync(HttpMethod.Post, url, new AddDriverRequest(mona with { FullName = "Ali T.", Document = new(IdentityDocumentKind.Passport, "X123") }, null)));
        var ali = mona with { FullName = "Ali T.", Document = new(IdentityDocumentKind.Passport, "x 123") };
        Assert.Equal((422, "IDENTITY_MISSING"), await Admin.RefusalAsync(HttpMethod.Post, url, new AddDriverRequest(ali with { Document = null }, Paper)));
        var signed = await Admin.PostAsync<OfficeReservationDetail>(url, new AddDriverRequest(ali, Paper));
        Assert.Contains(signed.Documents, row => row.Kind == "Amendment");
        Assert.Equal((409, "DOCUMENT_FROZEN"), await Admin.RefusalAsync(HttpMethod.Delete, $"{url}/{signed.Drivers[1].Id}"));
    }

    [Fact]
    public async Task Photos_are_checked_by_their_content_and_stay_with_the_staff()
    {
        var booked = (await BookAsync(Car, At(1, 9), At(4, 9))).Reservation.Id;
        var url = $"{Office}/reservations/{booked}/photos";
        async Task<HttpResponseMessage> SendAsync(byte[] bytes)
        {
            using var form = new MultipartFormDataContent();
            var part = new ByteArrayContent(bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(part, "file", "photo.png");
            return await Admin.Http.PostAsync(new Uri(url, UriKind.Relative), form);
        }

        using var script = await SendAsync([.. "<script>alert(1)</script>"u8, .. new byte[200]]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, script.StatusCode);
        using var good = await SendAsync([.. Convert.FromBase64String(Drawing), .. new byte[100]]);
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
    }

    [Fact]
    public async Task The_customer_downloads_the_contract_and_nobody_else()
    {
        var lina = await Api.RegisterAsync("sami@example.test");
        var offers = await lina.PostAsync<BookingCreated>("/api/agencies/jasmin/me/reservations",
            new BookingRequest(Car, At(1, 9), At(4, 9), 365_140, PaymentPlan.Half, PaymentWay.OnSite, "en", Sami), Guid.NewGuid());
        await ReceiveAsync(offers.Id, offers.AdvanceMillimes);
        Api.Clock.Advance(At(1, 9) - Api.Clock.GetUtcNow());
        var signed = await DepartAsync(offers.Id, new SignatureInput(SignatureMethod.Screen, Drawing));
        var contract = signed.Documents.Single(row => row.Kind == "Contract").FileId;
        var signature = await Database.OwnerScalarAsync<Guid>("SELECT id FROM fleetly.document_file WHERE kind = 'Signature'");
        var other = await Api.RegisterAsync("other@example.test");

        using var mine = await lina.SendAsync(HttpMethod.Get, $"/api/agencies/jasmin/me/files/{contract}");
        Assert.Equal("application/pdf", mine.Content.Headers.ContentType!.MediaType);
        Assert.Equal(404, (await lina.RefusalAsync(HttpMethod.Get, $"/api/agencies/jasmin/me/files/{signature}")).Status);
        Assert.Equal(404, (await other.RefusalAsync(HttpMethod.Get, $"/api/agencies/jasmin/me/files/{contract}")).Status);
        Assert.Equal(404, (await other.RefusalAsync(HttpMethod.Get, $"{Office}/files/{contract}")).Status);
    }
}
