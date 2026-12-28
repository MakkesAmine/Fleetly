namespace Fleetly.Api.Modules.Messages;

internal static class MessagesModule
{
    public static void AddMessages(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MessageOptions>(configuration.GetSection("Messages"));
        services.Configure<SiteOptions>(configuration.GetSection("Site"));
        services.Configure<EmailOptions>(configuration.GetSection("Email"));
        services.Configure<WhatsAppOptions>(configuration.GetSection("WhatsApp"));
        services.AddHttpClient(WhatsAppClient.ClientName, client =>
        {
            client.BaseAddress = new Uri("https://graph.facebook.com/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddSingleton<IMailTransport, SmtpTransport>();
        services.AddSingleton<WhatsAppClient>();
        services.AddScoped<Outbox>();
        services.AddScoped<LetterWriter>();
        services.AddScoped<MessageSender>();
        services.AddScoped<CustomerReminders>();
        services.AddHostedService<MessageSettingsCheck>();
    }
}
