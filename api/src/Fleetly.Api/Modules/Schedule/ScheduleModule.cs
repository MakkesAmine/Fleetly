using Fleetly.Api.Modules.Messages;
using Quartz;

namespace Fleetly.Api.Modules.Schedule;

[DisallowConcurrentExecution]
internal sealed class ExpireUnpaidJob(ScheduledWork work) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) => await work.ExpireUnpaidAsync(cancellationToken);
}

[DisallowConcurrentExecution]
internal sealed class RemindJob(ScheduledWork work) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) => await work.RemindAsync(cancellationToken);
}

[DisallowConcurrentExecution]
internal sealed class SendMessagesJob(MessageSender sender) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) => await sender.SendDueAsync(cancellationToken);
}

[DisallowConcurrentExecution]
internal sealed class RemindCustomersJob(CustomerReminders reminders) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) => await reminders.RemindAsync(cancellationToken);
}

[DisallowConcurrentExecution]
internal sealed class CleanJob(ScheduledWork work, MessageSender sender) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        await work.CleanPositionsAsync(cancellationToken);
        await sender.ForgetOldAsync(cancellationToken);
    }
}

internal static class ScheduleModule
{
    /// <summary>
    /// Quartz keeps nothing in the database: a missed run is caught up by the next one, because each task looks at the
    /// state of the business tables and not at the time it was supposed to run.
    /// </summary>
    public static void AddSchedule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ScheduledWork>();
        if (!configuration.GetValue("Schedule:Enabled", true))
        {
            return;
        }

        services.AddQuartz(quartz =>
        {
            Every<ExpireUnpaidJob>(quartz, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(10));
            Every<RemindJob>(quartz, TimeSpan.FromHours(1), TimeSpan.FromSeconds(20));
            Every<SendMessagesJob>(quartz, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
            Every<RemindCustomersJob>(quartz, TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(30));
            Every<CleanJob>(quartz, TimeSpan.FromHours(6), TimeSpan.FromSeconds(40));
        });
        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
    }

    private static void Every<T>(IQuartzBuilder quartz, TimeSpan interval, TimeSpan firstRun)
        where T : class, IJob =>
        quartz.ScheduleJob<T>(trigger => trigger.StartAt(DateTimeOffset.UtcNow + firstRun)
            .WithSimpleSchedule(schedule => schedule.WithInterval(interval).RepeatForever()));
}
