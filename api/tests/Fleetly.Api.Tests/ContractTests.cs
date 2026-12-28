using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;

namespace Fleetly.Api.Tests;

/// <summary>The contract before the signature: filled in, printed, sent. And the account behind each person.</summary>
public sealed class ContractTests(DatabaseServer server) : OfficeTest(server)
{
    private Guid Car => Jasmin.Vehicles[0];

    private async Task<Guid> BookedAsync() => (await BookAsync(Car, At(1, 9), At(4, 9))).Reservation.Id;

    private static async Task<string> PdfAsync(ApiClient reader, string url)
    {
        using var response = await reader.SendAsync(HttpMethod.Get, url);
        Assert.Equal((HttpStatusCode.OK, "application/pdf"), (response.StatusCode, response.Content.Headers.ContentType!.MediaType));
        return Encoding.ASCII.GetString(await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task A_draft_is_filled_in_and_printed_without_taking_a_number()
    {
        var booked = await BookedAsync();
        var before = await Admin.GetAsync<OfficeReservationDetail>($"{Office}/reservations/{booked}");
        Assert.False(before.Contract!.Filled);
        Assert.Contains(CarEquipment.SpareWheel, before.Contract.Form.Equipment);
        Assert.DoesNotContain(CarEquipment.ChildSeat, before.Contract.Form.Equipment);

        var filled = await FillAsync(booked, "Second key given.");

        Assert.True(filled.Contract!.Filled);
        Assert.Equal("Second key given.", filled.Contract.Form.SpecialTerms);
        Assert.Equal("00000000", filled.Customer.Document!.Number); // known next time as well
        Assert.StartsWith("%PDF", await PdfAsync(Admin, $"{Office}/reservations/{booked}/contract/file"), StringComparison.Ordinal);
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.document_counter WHERE kind = 'Contract'"));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.document_file WHERE kind = 'Contract'"));
    }

    [Fact]
    public async Task An_identity_card_has_eight_digits_and_a_signed_contract_is_closed()
    {
        var booked = await BookedAsync();
        var detail = await Admin.GetAsync<OfficeReservationDetail>($"{Office}/reservations/{booked}");
        var form = detail.Contract!.Form;
        ContractFillRequest With(string number) => new("+216 00 000 001", "4 rue du Lac", "Tunis",
            [new(detail.Drivers[0].Id, new(IdentityDocumentKind.NationalId, number))],
            new(form.PickupPlace, form.ReturnPlace, "", DepositMethod.Cash, form.Equipment, ""));
        var url = $"{Office}/reservations/{booked}/contract";

        Assert.Equal((422, "INVALID_NATIONAL_ID"), await Admin.RefusalAsync(HttpMethod.Put, url, With("1234")));
        Api.Clock.Advance(At(1, 9) - Api.Clock.GetUtcNow());
        var signed = await DepartAsync(booked);
        Assert.Equal((409, "DOCUMENT_FROZEN"), await Admin.RefusalAsync(HttpMethod.Put, url, With("12345678")));

        // The signed document is served as it was stored.
        var stored = signed.Documents.Single(row => row.Kind == "Contract").FileId;
        Assert.Equal(await PdfAsync(Admin, $"{Office}/files/{stored}"), await PdfAsync(Admin, $"{url}/file"));
    }

    [Fact]
    public async Task The_link_opens_the_contract_and_nothing_else()
    {
        var booked = await BookedAsync();
        await FillAsync(booked);
        var first = await Admin.PostAsync<ContractLinkCreated>($"{Office}/reservations/{booked}/contract/link");
        var link = await Admin.PostAsync<ContractLinkCreated>($"{Office}/reservations/{booked}/contract/link");
        static string Address(ContractLinkCreated created) => $"/api/agencies/jasmin/contracts/{created.Path.Split('/')[^1]}";
        var visitor = await Api.VisitorAsync();

        var shared = await visitor.GetAsync<SharedContract>(Address(link));

        Assert.Equal((ContractStatus.Draft, "Sami T.", 365_140L), (shared.Status, shared.DriverName, shared.TotalMillimes));
        await PdfAsync(visitor, $"{Address(link)}/file");
        Assert.NotNull((await Admin.GetAsync<OfficeReservationDetail>($"{Office}/reservations/{booked}")).Contract!.Link!.OpenedAt);
        Assert.Equal(404, (await visitor.RefusalAsync(HttpMethod.Get, Address(first))).Status); // replaced by the second one
        Assert.Equal(404, (await visitor.RefusalAsync(HttpMethod.Get, Address(link)[..^1] + "_")).Status);
        await SampleAgency.CreateAsync(Database, "corail");
        Assert.Equal(404, (await visitor.RefusalAsync(HttpMethod.Get, Address(link).Replace("jasmin", "corail", StringComparison.Ordinal))).Status);
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.contract_link WHERE token_hash = $1", link.Path.Split('/')[^1]));

        Api.Clock.Advance(TimeSpan.FromDays(12));
        Assert.Equal(404, (await visitor.RefusalAsync(HttpMethod.Get, Address(link))).Status);
    }

    [Theory]
    [InlineData(3, 21)]
    [InlineData(21, 21)]
    [InlineData(45, 45)]
    [InlineData(90, 90)]
    public async Task A_long_rental_is_searched_and_shown_whole(int days, int atLeast)
    {
        var visitor = await Api.VisitorAsync();
        var (from, to) = (At(2, 9), At(2 + days, 9));

        var found = await visitor.GetAsync<SearchResult>(
            $"/api/agencies/jasmin/offers?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}");

        Assert.All(found.Offers, offer => Assert.Equal(days, offer.Price!.Days));
        Assert.True(found.WindowTo > to);
        Assert.InRange((found.WindowTo - found.WindowFrom).TotalDays, atLeast, days + 21);
    }

    [Fact]
    public async Task Ninety_one_days_are_too_long()
    {
        var visitor = await Api.VisitorAsync();
        var url = $"/api/agencies/jasmin/offers?from={Uri.EscapeDataString(At(2, 9).ToString("O"))}&to={Uri.EscapeDataString(At(93, 9).ToString("O"))}";
        Assert.Equal(422, (await visitor.RefusalAsync(HttpMethod.Get, url)).Status);
    }

    [Fact]
    public async Task An_account_keeps_its_details_and_its_picture()
    {
        var details = new ProfileRequest("Admin Renamed", "+216 00 000 009", "5 rue des Oliviers", "Tunis", new(1990, 5, 4), "fr");
        var session = await Admin.PutAsync<SessionDto>("/api/accounts/me", details);

        Assert.Equal(new DateOnly(1990, 5, 4), session.Account!.BirthDate);
        Assert.Equal("Tunis", session.Agencies.Single().City);
        Assert.Contains((await Admin.GetAsync<TeamDto>($"{Office}/team")).Members, member => member.Name == "Admin Renamed" && member.Phone == "+216 00 000 009");
        Assert.Equal((422, "INVALID_BIRTH_DATE"), await Admin.RefusalAsync(HttpMethod.Put, "/api/accounts/me",
            details with { BirthDate = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-10) }));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, await SendPhotoAsync(Admin, [.. "<svg onload=alert(1)>"u8, .. new byte[200]]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await SendPhotoAsync(Admin, [.. Convert.FromBase64String(Drawing), .. new byte[1_100_000]]));
        Assert.Equal(HttpStatusCode.OK, await SendPhotoAsync(Admin, [.. Convert.FromBase64String(Drawing), .. new byte[100]]));
        var me = Admin.Session!.Account!.Id;
        var colleague = await Api.StaffAsync(Jasmin);
        var stranger = await Api.RegisterAsync("stranger@example.test");
        var corail = await SampleAgency.CreateAsync(Database, "corail");
        var rival = await Api.StaffAsync(corail, MemberRole.Admin);

        using (var seen = await colleague.SendAsync(HttpMethod.Get, $"{Office}/team/{me}/photo"))
        {
            Assert.Equal((HttpStatusCode.OK, "image/png"), (seen.StatusCode, seen.Content.Headers.ContentType!.MediaType));
        }

        Assert.Equal(404, (await stranger.RefusalAsync(HttpMethod.Get, $"{Office}/team/{me}/photo")).Status);
        Assert.Equal(404, (await rival.RefusalAsync(HttpMethod.Get, $"/api/office/corail/team/{me}/photo")).Status);
        Assert.Equal(404, (await stranger.RefusalAsync(HttpMethod.Get, "/api/accounts/me/photo")).Status);
    }

    private static async Task<HttpStatusCode> SendPhotoAsync(ApiClient client, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(part, "file", "me.png");
        using var response = await client.Http.PutAsync(new Uri("/api/accounts/me/photo", UriKind.Relative), form);
        return response.StatusCode;
    }
}
