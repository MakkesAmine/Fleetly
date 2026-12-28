using System.Net;
using System.Text.Json;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Fleetly.Api.Tests;

/// <summary>The code that proves an address, and the link that replaces a forgotten password.</summary>
public sealed class AccountCodeTests(DatabaseServer server) : StorefrontTest(server)
{
    private const string Lost = "lina@example.test";

    private async Task<string> CodeAsync()
    {
        await Api.SendMessagesAsync();
        return Api.Mail.Last(Lost).Facts.Single().Value;
    }

    private async Task<string> ResetTokenAsync(ApiClient visitor)
    {
        await visitor.PostAsync<string>("/api/password-resets", new ForgottenRequest(Lost));
        await Api.SendMessagesAsync();
        return Api.Mail.Last(Lost).Button!.Value.Url.Split("/reset/")[1];
    }

    [Fact]
    public async Task A_new_account_proves_its_address_before_it_books()
    {
        var client = await Api.RegisterAsync(Lost, confirmed: false);
        Assert.False(client.Session!.Account!.EmailConfirmed);
        Assert.Equal((403, "EMAIL_NOT_CONFIRMED"), await client.RefusalAsync(HttpMethod.Post, "/api/agencies/jasmin/me/reservations", Booking(Jasmin.Vehicles[0]), Guid.NewGuid()));
        var code = await CodeAsync();
        var wrong = code == "000000" ? "000001" : "000000";

        Assert.Equal((422, "WRONG_CODE"), await client.RefusalAsync(HttpMethod.Post, "/api/accounts/me/confirmation", new CodeRequest(wrong)));
        var session = await client.PostAsync<SessionDto>("/api/accounts/me/confirmation", new CodeRequest(code));

        Assert.True(session.Account!.EmailConfirmed);
        await BookAsync(client, Booking(Jasmin.Vehicles[0]));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.account_token"));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.outgoing_message WHERE kind = 'ConfirmEmail' AND data <> '{}'"));
    }

    [Fact]
    public async Task Trying_many_codes_at_once_gives_five_chances_only()
    {
        var client = await Api.RegisterAsync(Lost, confirmed: false);
        var code = await CodeAsync();
        var wrong = Enumerable.Range(0, 20).Select(i => i.ToString("000000", null)).Where(row => row != code).Take(12);
        await Task.WhenAll(wrong.Select(row => client.RefusalAsync(HttpMethod.Post, "/api/accounts/me/confirmation", new CodeRequest(row))));

        Assert.Equal((422, "WRONG_CODE"), await client.RefusalAsync(HttpMethod.Post, "/api/accounts/me/confirmation", new CodeRequest(code)));

        Assert.Equal((429, "CODE_JUST_SENT"), await client.RefusalAsync(HttpMethod.Post, "/api/accounts/me/confirmation/code"));
        Api.Clock.Advance(TimeSpan.FromSeconds(61));
        await client.PostAsync<string>("/api/accounts/me/confirmation/code");
        await client.PostAsync<SessionDto>("/api/accounts/me/confirmation", new CodeRequest(await CodeAsync()));
    }

    [Fact]
    public async Task A_code_is_too_old_after_a_quarter_of_an_hour_and_a_mailbox_cannot_be_flooded()
    {
        var client = await Api.RegisterAsync(Lost, confirmed: false);
        var code = await CodeAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(15.1));
        Assert.Equal((422, "WRONG_CODE"), await client.RefusalAsync(HttpMethod.Post, "/api/accounts/me/confirmation", new CodeRequest(code)));

        for (var i = 0; i < 4; i++)
        {
            await client.PostAsync<string>("/api/accounts/me/confirmation/code");
            Api.Clock.Advance(TimeSpan.FromSeconds(61));
        }

        Assert.Equal((429, "CODE_JUST_SENT"), await client.RefusalAsync(HttpMethod.Post, "/api/accounts/me/confirmation/code")); // five in the hour
        Api.Clock.Advance(TimeSpan.FromMinutes(45));
        await client.PostAsync<string>("/api/accounts/me/confirmation/code");
    }

    [Fact]
    public async Task A_forgotten_password_is_replaced_once_by_the_owner_of_the_mailbox()
    {
        await Api.RegisterAsync(Lost, confirmed: false);
        var visitor = await Api.VisitorAsync();
        for (var i = 0; i < 8; i++)
        {
            await visitor.RefusalAsync(HttpMethod.Post, "/api/session", new SignInRequest(Lost, "wrong-password"));
        }

        var token = await ResetTokenAsync(visitor);
        Assert.Equal((422, "LINK_EXPIRED"), await visitor.RefusalAsync(HttpMethod.Post, $"/api/password-resets/{token}x", new NewPasswordRequest("a-new-password")));
        var uses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => visitor.SendAsync(HttpMethod.Post, $"/api/password-resets/{token}", new NewPasswordRequest("a-new-password"))));

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.UnprocessableEntity], uses.Select(answer => answer.StatusCode).Order());
        Assert.Equal((401, "WRONG_CREDENTIALS"), await visitor.RefusalAsync(HttpMethod.Post, "/api/session", new SignInRequest(Lost, TestApi.Password)));
        var session = await visitor.PostAsync<SessionDto>("/api/session", new SignInRequest(Lost, "a-new-password")); // no longer locked
        Assert.True(session.Account!.EmailConfirmed);
        await Api.SendMessagesAsync();
        Assert.Equal("Votre mot de passe a changé", Api.Mail.Last(Lost).Subject);
    }

    [Fact]
    public async Task A_link_dies_after_an_hour_and_an_unknown_address_gets_the_same_answer()
    {
        await Api.RegisterAsync(Lost);
        var visitor = await Api.VisitorAsync();
        var token = await ResetTokenAsync(visitor);
        Api.Clock.Advance(TimeSpan.FromMinutes(61));

        Assert.Equal((422, "LINK_EXPIRED"), await visitor.RefusalAsync(HttpMethod.Post, $"/api/password-resets/{token}", new NewPasswordRequest("a-new-password")));
        Assert.Equal((422, "LINK_EXPIRED"), await visitor.RefusalAsync(HttpMethod.Post, "/api/password-resets/nonsense", new NewPasswordRequest("a-new-password")));

        var before = Api.Mail.Sent.Count;
        using var answer = await visitor.SendAsync(HttpMethod.Post, "/api/password-resets", new ForgottenRequest("nobody@example.test"));
        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        await Api.SendMessagesAsync();
        Assert.Equal(before, Api.Mail.Sent.Count);
    }
}

/// <summary>The outbox: written with what it announces, sent once, and tried again when the mail service is down.</summary>
public sealed class OutboxTests(DatabaseServer server) : StorefrontTest(server)
{
    private Task<string> StateAsync(string kind) => Database.OwnerScalarAsync<string>("SELECT status FROM fleetly.outgoing_message WHERE kind = $1", kind);

    private async Task<BookingCreated> BookedAsync(CustomerInput? customer = null)
    {
        var client = await Api.RegisterAsync("lina@example.test");
        await Api.SendMessagesAsync(); // the code of the account
        return await BookAsync(client, Booking(Jasmin.Vehicles[0], customer: customer));
    }

    [Fact]
    public async Task A_booking_tells_the_customer_how_to_pay_and_warns_the_agency()
    {
        var booked = await BookedAsync(Lina with { Email = "somebody-else@example.test" });

        await Api.SendMessagesAsync();

        var letter = Api.Mail.Last("lina@example.test"); // the proven address, not the typed one
        Assert.DoesNotContain(Api.Mail.Sent, row => row.Recipient == "somebody-else@example.test");
        Assert.Equal(("jasmin", "contact@example.test"), (letter.SenderName, letter.ReplyTo));
        Assert.Contains(letter.Facts, fact => fact.Value == "99 000 0000000000001 13");
        Assert.Contains(letter.Facts, fact => fact.Value == "TN5999000000000000000113");
        Assert.Contains("183,000", letter.Paragraphs[0], StringComparison.Ordinal);
        Assert.Contains(booked.Code, letter.Subject, StringComparison.Ordinal);
        Assert.Equal($"https://rent.example.org/a/jasmin/me/{booked.Id}", letter.Button!.Value.Url);
        Assert.DoesNotContain("{{", letter.Text() + letter.Html(), StringComparison.Ordinal);
        var notice = Api.Mail.Last("contact@example.test");
        Assert.StartsWith("Nouvelle demande", notice.Subject, StringComparison.Ordinal);
        Assert.Equal($"https://rent.example.org/office/jasmin/reservations/{booked.Id}", notice.Button!.Value.Url);
    }

    [Fact]
    public async Task What_people_type_stays_text_in_an_e_mail()
    {
        await BookedAsync(Lina with { FullName = "<img src=x onerror=alert(1)>" });
        await Api.SendMessagesAsync();

        var html = Api.Mail.Last("lina@example.test").Html();

        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
        Assert.Contains("&lt;img", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_is_sent_for_a_booking_that_was_refused()
    {
        var client = await Api.RegisterAsync("lina@example.test");
        await Api.SendMessagesAsync();
        await client.RefusalAsync(HttpMethod.Post, "/api/agencies/jasmin/me/reservations", Booking(Jasmin.Vehicles[0], total: 1), Guid.NewGuid());

        Assert.Equal(0, await Api.SendMessagesAsync());
    }

    [Fact]
    public async Task Several_servers_never_send_the_same_message_twice()
    {
        var clients = await Task.WhenAll(Enumerable.Range(0, 3).Select(i => Api.RegisterAsync($"c{i}@example.test")));
        await Task.WhenAll(clients.Select((client, i) => BookAsync(client, Booking(Jasmin.Vehicles[i]))));

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Api.SendMessagesAsync()));

        // For each: the code of the account, the booking, and the notice to the agency.
        Assert.Equal(9, Api.Mail.Sent.Count);
        Assert.Equal(9L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.outgoing_message WHERE status = 'Sent' AND attempts = 1"));
    }

    [Fact]
    public async Task A_mail_service_that_is_down_is_tried_again_and_the_team_sees_a_failure()
    {
        var booked = await BookedAsync();
        Api.Mail.Failure = new DelayedMessageException("Down");
        await Api.SendMessagesAsync();
        Assert.Equal("Waiting", await StateAsync("Customer"));
        Assert.Equal(0, await Api.SendMessagesAsync()); // not at once

        Api.Mail.Failure = null;
        Api.Clock.Advance(TimeSpan.FromMinutes(2));
        await Api.SendMessagesAsync();
        Assert.Equal("Sent", await StateAsync("Customer"));

        Api.Mail.Failure = new RefusedMessageException("No such mailbox");
        await PayAsync(booked.Id, 183_000);
        await Api.SendMessagesAsync();
        var messages = (await (await StaffAsync()).GetAsync<OfficeReservationDetail>($"{Desk}/reservations/{booked.Id}")).Messages;
        Assert.Equal([(CustomerMessageKind.Confirmed, MessageStatus.Failed), (CustomerMessageKind.Requested, MessageStatus.Sent)],
            messages.Select(row => (row.Kind, row.EmailStatus!.Value)));
        Assert.StartsWith("Bonjour Lina M., votre réservation", messages[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Six_failures_in_a_row_are_enough()
    {
        await BookedAsync();
        Api.Mail.Failure = new DelayedMessageException("Down");
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal("Waiting", await StateAsync("Customer"));
            await Api.SendMessagesAsync();
            Api.Clock.Advance(TimeSpan.FromHours(6.1));
        }

        Assert.Equal("Failed", await StateAsync("Customer"));
        Assert.Equal(0, await Api.SendMessagesAsync());
    }

    [Fact]
    public async Task An_address_that_cannot_exist_is_skipped_on_a_public_server()
    {
        await using var real = new TestApi(Database, realAddresses: true);
        await real.RegisterAsync("lina@example.test");

        await real.SendMessagesAsync();

        Assert.Empty(real.Mail.Sent);
        Assert.Equal("Skipped", await StateAsync("ConfirmEmail"));
    }

    [Fact]
    public async Task A_new_colleague_receives_the_invitation()
    {
        var staff = await StaffAsync();
        var link = await staff.PostAsync<InvitationLink>($"{Desk}/team/invitations", new InvitationRequest("mona@example.test", MemberRole.Employee));
        await Api.SendMessagesAsync();

        Assert.Equal($"https://rent.example.org/invitation/{link.Token}", Api.Mail.Last("mona@example.test").Button!.Value.Url);
        var early = await Api.RegisterAsync("mona@example.test", confirmed: false);
        Assert.Equal((403, "EMAIL_NOT_CONFIRMED"), await early.RefusalAsync(HttpMethod.Post, $"/api/invitations/{link.Token}"));
        await Database.OwnerAsync("UPDATE fleetly.app_user SET email_confirmed_at = now()");
        Assert.Single((await early.PostAsync<SessionDto>($"/api/invitations/{link.Token}")).Agencies);
    }

    [Fact]
    public async Task Only_the_sender_opens_the_box()
    {
        await BookedAsync();
        const string read = "SELECT count(*) FROM fleetly.outgoing_message";
        Assert.Equal(0L, await Database.AsAppAsync(Jasmin.Id, "staff", read));
        Assert.Equal(0L, await Database.AsAppAsync(Jasmin.Id, "customer", read, Jasmin.CustomerId));
        Assert.Equal(3L, await Database.AsAppAsync(null, "sender", read));
        Assert.Equal(0L, await Database.AsAppAsync(null, "sender", "SELECT count(*) FROM fleetly.customer"));

        var other = await SampleAgency.CreateAsync(Database, "corail");
        await Assert.ThrowsAsync<PostgresException>(() => Database.AsAppAsync(other.Id, "staff", $"""
            INSERT INTO fleetly.outgoing_message (agency_id, channel, kind, recipient, next_attempt_at, expires_at, created_at)
            VALUES ('{Jasmin.Id}', 'Email', 'Invitation', 'x@example.test', now(), now(), now())
            """));
    }
}

public sealed class ReminderTests(DatabaseServer server) : OfficeTest(server)
{
    private Task<long> CountAsync(CustomerMessageKind kind) =>
        Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.customer_message WHERE kind = $1", kind.ToString());

    private async Task RemindAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CustomerReminders>().RemindAsync(TestContext.Current.CancellationToken);
    }

    private void GoTo(DateTimeOffset moment) => Api.Clock.Advance(moment - Api.Clock.GetUtcNow());

    [Fact]
    public async Task The_customer_is_reminded_once_before_the_departure_and_never_at_night()
    {
        GoTo(At(1, 10));
        await BookAsync(Jasmin.Vehicles[0], At(3, 9), At(6, 9));
        await RemindAsync();
        Assert.Equal(0L, await CountAsync(CustomerMessageKind.PickupReminder)); // two days before: too early

        GoTo(At(2, 3));
        await RemindAsync();
        Assert.Equal(0L, await CountAsync(CustomerMessageKind.PickupReminder)); // three in the morning

        GoTo(At(0, 10));
        await Task.WhenAll(RemindAsync(), RemindAsync(), RemindAsync());
        await RemindAsync();
        Assert.Equal(1L, await CountAsync(CustomerMessageKind.PickupReminder));
        await Api.SendMessagesAsync();
        Assert.Contains("365,140", Api.Mail.Last("sami@example.test").Paragraphs[0], StringComparison.Ordinal); // what is left to bring
    }

    [Fact]
    public async Task The_return_is_announced_then_the_delay_and_an_extension_starts_again()
    {
        var running = await StartAsync(Jasmin.Vehicles[0]);
        var end = running.Reservation.EndsAt;
        GoTo(end.AddHours(-20).AddHours(5)); // two in the afternoon the day before
        await RemindAsync();
        Assert.Equal(1L, await CountAsync(CustomerMessageKind.ReturnReminder));

        var newEnd = end.AddDays(2);
        await Admin.PostAsync<OfficeReservationDetail>($"{Office}/reservations/{running.Reservation.Id}/extension", new ExtensionRequest(newEnd, 243_760, Paper, Cash(243_760)));
        GoTo(newEnd.AddHours(-15));
        await RemindAsync();
        Assert.Equal(2L, await CountAsync(CustomerMessageKind.ReturnReminder));

        GoTo(newEnd.AddHours(2));
        await RemindAsync();
        await RemindAsync();
        Assert.Equal(1L, await CountAsync(CustomerMessageKind.Late));
    }

    [Fact]
    public async Task A_request_about_to_expire_is_reminded_unless_a_transfer_is_declared()
    {
        GoTo(At(1, 18));
        var clients = await Task.WhenAll(Api.RegisterAsync("one@example.test"), Api.RegisterAsync("two@example.test"));
        var ids = new List<Guid>();
        foreach (var (client, car) in clients.Zip(Jasmin.Vehicles))
        {
            ids.Add((await client.PostAsync<BookingCreated>("/api/agencies/jasmin/me/reservations",
                new BookingRequest(car, At(10, 9), At(13, 9), 365_140, PaymentPlan.Half, PaymentWay.Transfer, "fr", Sami), Guid.NewGuid())).Id);
        }

        await clients[1].PostAsync<string>($"/api/agencies/jasmin/me/reservations/{ids[1]}/transfer", new TransferRequest("VIR 9"));
        GoTo(At(2, 9));

        await RemindAsync();

        Assert.Equal(1L, await CountAsync(CustomerMessageKind.PaymentReminder));
        await Api.SendMessagesAsync();
        Assert.Contains(Api.Mail.Sent, letter => letter.Recipient == "contact@example.test" && letter.Subject.StartsWith("Virement annoncé", StringComparison.Ordinal));
        Assert.StartsWith("Il reste", Api.Mail.Last("one@example.test").Subject, StringComparison.Ordinal);
    }
}

public sealed class WhatsAppTests(DatabaseServer server) : StorefrontTest(server)
{
    [Fact]
    public async Task A_customer_who_agreed_receives_the_approved_template_and_the_others_nothing()
    {
        await using var api = new TestApi(Database, whatsApp: true);
        var yes = await api.RegisterAsync("yes@example.test");
        var no = await api.RegisterAsync("no@example.test");
        await BookAsync(yes, Booking(Jasmin.Vehicles[0], customer: Lina with { Phone = "+33 6 39 98 00 00", AcceptsWhatsapp = true }));
        await BookAsync(no, Booking(Jasmin.Vehicles[1], customer: Lina with { Phone = "+33 6 39 98 00 01" }));

        await api.SendMessagesAsync();

        var (address, token, body) = Assert.Single(api.Meta.Requests);
        Assert.Equal(("https://graph.facebook.com/v27.0/1000/messages", "Bearer test-token"), (address, token));
        using var json = JsonDocument.Parse(body);
        Assert.Equal("33639980000", json.RootElement.GetProperty("to").GetString());
        var template = json.RootElement.GetProperty("template");
        Assert.Equal(("fleetly_requested", "fr"), (template.GetProperty("name").GetString(), template.GetProperty("language").GetProperty("code").GetString()));
        var parameters = template.GetProperty("components")[0].GetProperty("parameters").EnumerateArray().ToDictionary(row => row.GetProperty("parameter_name").GetString()!, row => row.GetProperty("text").GetString()!);
        Assert.Equal("Lina M.", parameters["customer"]);
        Assert.Contains(SampleAgency.Rib[5..18], parameters["how"], StringComparison.Ordinal);
        Assert.Equal(1L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.outgoing_message WHERE channel = 'WhatsApp' AND status = 'Sent' AND provider_id = 'wamid.1'"));
        Assert.Equal(1L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.outgoing_message WHERE channel = 'WhatsApp' AND status = 'Skipped'"));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"message":"Template name does not exist","code":132001}}""", "Failed")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"message":"Rate limit hit","code":130429}}""", "Waiting")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "<html>", "Waiting")]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"message":"Token expired","code":190}}""", "Failed")]
    public async Task A_refusal_is_final_and_a_busy_service_is_tried_again(HttpStatusCode status, string answer, string expected)
    {
        await using var api = new TestApi(Database, whatsApp: true);
        (api.Meta.Status, api.Meta.Answer) = (status, answer);
        await BookAsync(await api.RegisterAsync("lina@example.test"), Booking(Jasmin.Vehicles[0], customer: Lina with { Phone = "20 000 000", AcceptsWhatsapp = true }));

        await api.SendMessagesAsync();

        Assert.Equal(expected, await Database.OwnerScalarAsync<string>("SELECT status FROM fleetly.outgoing_message WHERE channel = 'WhatsApp'"));
        Assert.Equal("Sent", await Database.OwnerScalarAsync<string>("SELECT status FROM fleetly.outgoing_message WHERE kind = 'Customer' AND channel = 'Email'"));
    }

    [Theory]
    [InlineData("+216 20 000 000", "21620000000")]
    [InlineData("20 000 000", "21620000000")]
    [InlineData("0033 6 39 98 01 23", "33639980123")] // a range kept for fiction
    [InlineData("+33639980123", "33639980123")]
    [InlineData("+216 00 000 100", null)] // the invented numbers of the demo
    [InlineData("+216 20 12", null)]
    [InlineData("call me", null)]
    public void A_number_is_written_the_way_the_network_wants_it(string typed, string? expected) =>
        Assert.Equal(expected, WhatsAppClient.Number(typed));
}

/// <summary>The words sent to customers, and the file to submit to Meta, which is written from them.</summary>
public sealed class PhraseTests
{
    private static readonly string[] Locales = ["fr", "en"];
    private static readonly string[] ExampleLinks = ["https://YOUR-DOMAIN/a/jasmin/contract/example"];
    private static readonly JsonSerializerOptions Readable =
        new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly Dictionary<string, (string Fr, string En)> Examples = new()
    {
        ["customer"] = ("Lina Mansour", "Lina Mansour"),
        ["agency"] = ("Jasmin Location", "Jasmin Location"),
        ["phone"] = ("+216 00 000 000", "+216 00 000 000"),
        ["place"] = ("12 avenue de Carthage, Tunis", "12 avenue de Carthage, Tunis"),
        ["code"] = ("R-7K2M9Q", "R-7K2M9Q"),
        ["car"] = ("Kia Picanto", "Kia Picanto"),
        ["start"] = ("ven. 15 janv. 2027 à 09:00", "Fri 15 Jan 2027 at 09:00"),
        ["end"] = ("lun. 18 janv. 2027 à 09:00", "Mon 18 Jan 2027 at 09:00"),
        ["deadline"] = ("mer. 13 janv. 2027 à 18:00", "Wed 13 Jan 2027 at 18:00"),
        ["amount"] = ("183,000 DT", "183.000 TND"),
        ["refund"] = ("183,000 DT", "183.000 TND"),
        ["balance"] = ("182,140 DT", "182.140 TND"),
        ["deposit"] = ("800,000 DT", "800.000 TND"),
        ["how"] = ("à l'agence, 12 avenue de Carthage, Tunis", "at the agency, 12 avenue de Carthage, Tunis"),
        ["method"] = ("en espèces", "in cash"),
        ["reason"] = ("la voiture est en panne", "the car broke down"),
        ["from"] = ("Kia Picanto", "Kia Picanto"),
        ["to"] = ("Hyundai i10", "Hyundai i10"),
    };

    [Fact]
    public void Every_message_says_the_same_thing_in_both_languages()
    {
        Assert.Equal(Enum.GetValues<CustomerMessageKind>(), Phrases.All.Keys.Order());
        foreach (var (kind, phrase) in Phrases.All)
        {
            Assert.True(Phrases.Words(phrase.Fr).Order().SequenceEqual(Phrases.Words(phrase.En).Order()), $"{kind}: the two languages do not use the same values");
            Assert.All(Phrases.Words(phrase.Fr + phrase.SubjectFr + phrase.SubjectEn), word => Assert.Contains(word, Examples.Keys));
            // Meta refuses a template that starts or ends with a value, or that is too long.
            Assert.All([phrase.Fr, phrase.En], text => Assert.True(!text.StartsWith("{{", StringComparison.Ordinal) && !text.TrimEnd('.').EndsWith("}}", StringComparison.Ordinal) && text.Length < 1024, $"{kind}: {text}"));
        }
    }

    /// <summary>Set UPDATE_TEMPLATES=1 to write the file again after changing the words.</summary>
    [Fact]
    public async Task The_templates_to_submit_to_Meta_are_up_to_date()
    {
        var templates = Phrases.All.SelectMany(entry => Locales.Select(locale => Template(entry.Key, entry.Value.Body(locale), locale)));
        var written = JsonSerializer.Serialize(templates, Readable).ReplaceLineEndings("\n") + "\n";
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "docker-compose.yml")))
        {
            root = root.Parent!;
        }

        var file = Path.Combine(root.FullName, "deploy", "whatsapp", "templates.json");
        if (Environment.GetEnvironmentVariable("UPDATE_TEMPLATES") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, written, TestContext.Current.CancellationToken);
        }

        Assert.Equal(written, (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n"));
    }

    private static object Template(CustomerMessageKind kind, string body, string locale)
    {
        var components = new List<object>
        {
            new
            {
                type = "BODY",
                text = body,
                example = new { body_text_named_params = Phrases.Words(body).Select(word => new { param_name = word, example = locale == "en" ? Examples[word].En : Examples[word].Fr }) },
            },
        };
        if (kind == CustomerMessageKind.ContractSent)
        {
            components.Add(new
            {
                type = "BUTTONS",
                buttons = new[] { new { type = "URL", text = locale == "en" ? "Read my contract" : "Lire mon contrat", url = "https://YOUR-DOMAIN/{{1}}", example = ExampleLinks } },
            });
        }

        return new { name = WhatsAppClient.TemplateName(kind), language = locale, category = "UTILITY", parameter_format = "NAMED", components };
    }
}
