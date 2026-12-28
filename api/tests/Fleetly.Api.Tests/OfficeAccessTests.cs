using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Platform;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fleetly.Api.Tests;

/// <summary>Who may do what in the back office.</summary>
public sealed class OfficeAccessTests(DatabaseServer server) : OfficeTest(server)
{
    [Fact]
    public void Every_endpoint_says_who_it_is_for()
    {
        var routes = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        var silent = routes.Where(route => route.Metadata.GetMetadata<Audience>() is null)
            .Select(route => route.RoutePattern.RawText).Where(path => path is not ("/health/live" or "/health/ready" or "/api/openapi.json"));

        Assert.True(routes.Count > 70);
        Assert.Empty(silent);
    }

    [Fact]
    public async Task Strangers_and_other_agencies_find_nothing()
    {
        var corail = await SampleAgency.CreateAsync(Database, "corail");
        var stranger = await Api.RegisterAsync("stranger@example.test");
        var rival = await Api.StaffAsync(corail, MemberRole.Admin);
        var visitor = await Api.VisitorAsync();
        var reservation = (await BookAsync(Jasmin.Vehicles[0], At(5, 9), At(8, 9))).Reservation.Id;

        foreach (var path in new[] { "today", "calendar?from=2027-01-01&days=7", "reservations", "vehicles", "invoices", "dashboard", "settings", "journal", "register?from=2027-01-01&to=2027-02-01", "map" })
        {
            Assert.Equal((404, "NOT_FOUND"), await stranger.RefusalAsync(HttpMethod.Get, $"{Office}/{path}"));
            Assert.Equal((404, "NOT_FOUND"), await rival.RefusalAsync(HttpMethod.Get, $"{Office}/{path}"));
            Assert.Equal(401, (await visitor.RefusalAsync(HttpMethod.Get, $"{Office}/{path}")).Status);
        }

        // With the address of their own agency and the identifiers of another
        const string own = "/api/office/corail";
        Assert.Equal(404, (await rival.RefusalAsync(HttpMethod.Get, $"{own}/reservations/{reservation}")).Status);
        Assert.Equal(404, (await rival.RefusalAsync(HttpMethod.Get, $"{own}/vehicles/{Jasmin.Vehicles[0]}")).Status);
        Assert.Equal(404, (await rival.RefusalAsync(HttpMethod.Get, $"{own}/customers/{Jasmin.CustomerId}")).Status);
        Assert.Equal(404, (await rival.RefusalAsync(HttpMethod.Put, $"{own}/reservations/{reservation}/vehicle", new MoveRequest(corail.Vehicles[0]))).Status);
        Assert.Equal(404, (await rival.RefusalAsync(HttpMethod.Post, $"{own}/vehicles/{Jasmin.Vehicles[0]}/leave", new LeaveRequest(VehicleStatus.Sold))).Status);
        Assert.Equal(404, (await rival.RefusalAsync(HttpMethod.Post, $"{own}/reservations", new DeskBookingRequest(Jasmin.Vehicles[1], At(5, 9), At(8, 9), "fr", null, Sami), Guid.NewGuid())).Status);
    }

    [Fact]
    public async Task An_employee_works_but_does_not_administer()
    {
        var employee = await Api.StaffAsync(Jasmin);

        await employee.GetAsync<TodayDto>($"{Office}/today");
        foreach (var path in new[] { "dashboard", "settings", "team", "journal", "expenses", "register?from=2027-01-01&to=2027-02-01" })
        {
            Assert.Equal((403, "ADMIN_ONLY"), await employee.RefusalAsync(HttpMethod.Get, $"{Office}/{path}"));
        }

        Assert.Equal((403, "ADMIN_ONLY"), await employee.RefusalAsync(HttpMethod.Post, $"{Office}/vehicles/{Jasmin.Vehicles[0]}/leave", new LeaveRequest(VehicleStatus.Sold)));
        Assert.Equal((403, "ADMIN_ONLY"), await employee.RefusalAsync(HttpMethod.Put, $"{Office}/classes/{Jasmin.ClassId}", new ClassRequest("City", VehicleCategory.City, 1, 0, 18, 0)));
    }

    [Fact]
    public async Task Someone_invited_joins_with_their_own_address_and_leaves_at_once()
    {
        var link = await Admin.PostAsync<InvitationLink>($"{Office}/team/invitations", new InvitationRequest("new@example.test", MemberRole.Employee));
        var wrong = await Api.RegisterAsync("wrong@example.test");
        var newcomer = await Api.RegisterAsync("new@example.test");

        Assert.Equal((403, "OTHER_ADDRESS"), await wrong.RefusalAsync(HttpMethod.Post, $"/api/invitations/{link.Token}"));
        Assert.Equal("jasmin", (await newcomer.PostAsync<SessionDto>($"/api/invitations/{link.Token}")).Agencies[0].Slug);
        Assert.Equal(404, (await newcomer.RefusalAsync(HttpMethod.Post, $"/api/invitations/{link.Token}")).Status); // used once
        await newcomer.GetAsync<TodayDto>($"{Office}/today");

        using var removed = await Admin.SendAsync(HttpMethod.Delete, $"{Office}/team/{newcomer.Session!.Account!.Id}");
        Assert.True(removed.IsSuccessStatusCode);
        Assert.Equal(404, (await newcomer.RefusalAsync(HttpMethod.Get, $"{Office}/today")).Status);
    }

    [Fact]
    public async Task Two_administrators_cannot_remove_each_other()
    {
        var second = await Api.StaffAsync(Jasmin, MemberRole.Admin, "second@example.test");

        var answers = await Task.WhenAll(
            Admin.SendAsync(HttpMethod.Delete, $"{Office}/team/{second.Session!.Account!.Id}"),
            second.SendAsync(HttpMethod.Delete, $"{Office}/team/{Admin.Session!.Account!.Id}"));

        Assert.Equal(1, answers.Count(answer => answer.IsSuccessStatusCode));
        Assert.Equal(1L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.agency_member WHERE role = 'Admin'"));
    }

    [Fact]
    public async Task Invalid_forms_are_refused_before_anything_is_written()
    {
        var url = $"{Office}/reservations";
        var good = new DeskBookingRequest(Jasmin.Vehicles[0], At(5, 9), At(8, 9), "fr", null, Sami);

        Assert.Equal(400, (await Admin.RefusalAsync(HttpMethod.Post, url, good with { Customer = Sami with { Email = "not an address" } }, Guid.NewGuid())).Status);
        Assert.Equal(400, (await Admin.RefusalAsync(HttpMethod.Post, url, good with { Locale = "xx" }, Guid.NewGuid())).Status);
        Assert.Equal(400, (await Admin.RefusalAsync(HttpMethod.Post, url, good)).Status); // no idempotency key
        Assert.Equal(400, (await Admin.RefusalAsync(HttpMethod.Get, $"{Office}/calendar?from=2027-01-01&days=4000")).Status);
        Assert.Equal(400, (await Admin.RefusalAsync(HttpMethod.Post, $"{Office}/vehicles/{Jasmin.Vehicles[0]}/papers",
            new { kind = 99, reference = "R", issuedOn = "2027-01-01", expiresOn = "2028-01-01" })).Status);
    }
}
