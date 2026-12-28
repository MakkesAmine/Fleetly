using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;
using Fleetly.Domain.Fleet;
using Npgsql;

namespace Fleetly.Api.Tests;

/// <summary>An agency opens from the site, without any command.</summary>
public sealed class AgencyOpeningTests(DatabaseServer server) : StorefrontTest(server)
{
    private const string Medina = "/api/office/medina";

    private static NewAgencyRequest Request(string slug = "medina") => new(
        "Medina Cars", slug, "Medina Cars SARL", "12 avenue Farhat Hached", "Sfax", "0000999X/A/M/000", "+216 00 000 999", "contact@medina.example");

    private static NewVehicleRequest Car(Guid classId) => new(classId, "First car", "555 TU 1", VehicleBody.Hatch, "#35B4F2",
        FuelType.Petrol, Gearbox.Manual, 5, 5, DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(-2), 100, "renault-clio", 2026);

    [Fact]
    public async Task A_person_opens_an_agency_and_rents_its_first_car()
    {
        var founder = await Api.RegisterAsync("founder@example.test");

        var session = await founder.PostAsync<SessionDto>("/api/agencies", Request());

        Assert.Equal(("medina", MemberRole.Admin), (session.Agencies[0].Slug, session.Agencies[0].Role));
        Assert.Equal(new FirstSteps(Vehicle: false, Bank: false, Team: false), (await founder.GetAsync<TodayDto>($"{Medina}/today")).FirstSteps);
        Assert.DoesNotContain(await founder.GetAsync<List<AgencyCard>>("/api/agencies"), card => card.Slug == "medina"); // nothing to rent yet
        Assert.False((await founder.GetAsync<AgencyProfile>("/api/agencies/medina")).Demo);
        var classes = await founder.GetAsync<List<PricedClass>>($"{Medina}/classes");
        Assert.Equal(StarterClasses.For(Guid.Empty).Select(row => row.Name), classes.Select(row => row.Name));

        await founder.PostAsync<Guid>($"{Medina}/vehicles", Car(classes[0].Id));
        using var bank = await founder.SendAsync(HttpMethod.Put, $"{Medina}/bank", new BankRequest("Banque test", "Medina Cars SARL", SampleAgency.Rib));
        Assert.True(bank.IsSuccessStatusCode);
        await founder.PostAsync<InvitationLink>($"{Medina}/team/invitations", new InvitationRequest("mona@example.test", MemberRole.Employee));

        Assert.Equal(new FirstSteps(Vehicle: true, Bank: true, Team: true), (await founder.GetAsync<TodayDto>($"{Medina}/today")).FirstSteps);
        Assert.Equal("agency.opened", (await founder.GetAsync<JournalPage>($"{Medina}/journal")).Items[^1].Action);
        // The founder of one agency is nobody in another.
        Assert.Equal(404, (await founder.RefusalAsync(HttpMethod.Get, $"{Desk}/today")).Status);
    }

    [Fact]
    public async Task An_address_belongs_to_one_agency_and_is_well_written()
    {
        var founder = await Api.RegisterAsync("founder@example.test");

        Assert.Equal((409, "SLUG_TAKEN"), await founder.RefusalAsync(HttpMethod.Post, "/api/agencies", Request("jasmin")));
        foreach (var wrong in new[] { "Medina", "me", "-medina", "medina-", "medina cars", "../office" })
        {
            Assert.Equal(400, (await founder.RefusalAsync(HttpMethod.Post, "/api/agencies", Request(wrong))).Status);
        }

        Assert.Equal(1L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.agency")); // nothing half open
        await founder.PostAsync<SessionDto>("/api/agencies", Request());
    }

    [Fact]
    public async Task Two_people_who_want_the_same_address_at_once_get_one_agency()
    {
        var founders = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Api.RegisterAsync($"f{i}@example.test")));

        var answers = await Task.WhenAll(founders.Select(founder => founder.SendAsync(HttpMethod.Post, "/api/agencies", Request())));

        Assert.Equal(1, answers.Count(answer => answer.IsSuccessStatusCode));
        Assert.Equal(1L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.agency_member m JOIN fleetly.agency a ON a.id = m.agency_id WHERE a.slug = 'medina'"));
    }

    [Fact]
    public async Task An_account_opens_three_agencies_even_with_many_clicks_and_only_with_a_proven_address()
    {
        var early = await Api.RegisterAsync("early@example.test", confirmed: false);
        Assert.Equal((403, "EMAIL_NOT_CONFIRMED"), await early.RefusalAsync(HttpMethod.Post, "/api/agencies", Request()));
        Assert.Equal(401, (await (await Api.VisitorAsync()).RefusalAsync(HttpMethod.Post, "/api/agencies", Request())).Status);

        var founder = await Api.RegisterAsync("founder@example.test");
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => founder.SendAsync(HttpMethod.Post, "/api/agencies", Request($"medina-{i}"))));

        Assert.Equal(3, answers.Count(answer => answer.IsSuccessStatusCode));
        Assert.Equal((409, "TOO_MANY_AGENCIES"), await founder.RefusalAsync(HttpMethod.Post, "/api/agencies", Request("medina-9")));
    }

    [Fact]
    public async Task The_application_opens_only_the_agency_of_its_session_and_never_a_demonstration_one()
    {
        static string Insert(Guid id, string demo) => $"""
            INSERT INTO fleetly.agency (id, slug, name, legal_name, address, city, tax_id, phone, email, demo)
            VALUES ('{id}', 'forged', 'Forged', 'Forged', 'x', 'x', 'x', 'x', 'x', {demo})
            """;
        var mine = Guid.CreateVersion7();

        await Assert.ThrowsAsync<PostgresException>(() => Database.AsAppAsync(mine, "system", Insert(Guid.CreateVersion7(), "false")));
        await Assert.ThrowsAsync<PostgresException>(() => Database.AsAppAsync(mine, "system", Insert(mine, "true")));
        await Assert.ThrowsAsync<PostgresException>(() => Database.AsAppAsync(mine, "customer", Insert(mine, "false")));
    }

    [Fact]
    public async Task A_category_is_added_changed_and_removed_as_long_as_nothing_uses_it()
    {
        var staff = await StaffAsync();
        var request = new ClassRequest("Cabriolet", VehicleCategory.Sedan, 200_000, 2_000_000, 25, 3);

        var id = await staff.PostAsync<Guid>($"{Desk}/classes", request);
        Assert.Equal((409, "ALREADY_EXISTS"), await staff.RefusalAsync(HttpMethod.Post, $"{Desk}/classes", request));
        using var changed = await staff.SendAsync(HttpMethod.Put, $"{Desk}/classes/{id}", request with { Category = VehicleCategory.Suv });
        Assert.True(changed.IsSuccessStatusCode);
        var row = (await staff.GetAsync<List<PricedClass>>($"{Desk}/classes"))[^1];
        Assert.Equal(("Cabriolet", VehicleCategory.Suv), (row.Name, row.Category)); // above the others

        using var removed = await staff.SendAsync(HttpMethod.Delete, $"{Desk}/classes/{id}");
        Assert.True(removed.IsSuccessStatusCode);
        Assert.Equal((409, "CLASS_IN_USE"), await staff.RefusalAsync(HttpMethod.Delete, $"{Desk}/classes/{Jasmin.ClassId}"));
    }
}
