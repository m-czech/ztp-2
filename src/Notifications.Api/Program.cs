using System.Text.Json.Serialization;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.PostgreSql;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notifications.Api.Scheduling;
using Notifications.Api.Services;
using Notifications.Contracts;
using Notifications.Core.Messaging;
using Notifications.Core.Persistence;
using Notifications.Core.Scheduling;

var builder = WebApplication.CreateBuilder(args);
var migrateOnly = args.Contains("--migrate-only");
var connectionString = builder.Configuration.GetConnectionString("Notifications")
                       ?? throw new InvalidOperationException("Missing connection string 'Notifications'.");

// --- Persistence & domain services ---------------------------------------------------------------
builder.Services.AddNotificationsDb(builder.Configuration);
builder.Services.Configure<QuietHoursOptions>(builder.Configuration.GetSection(QuietHoursOptions.SectionName));
builder.Services.AddSingleton(sp => new QuietHoursPolicy(sp.GetRequiredService<IOptions<QuietHoursOptions>>().Value));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<NotificationService>();

if (!migrateOnly)
{
    // --- Hangfire: durable scheduling (jobs stored in PostgreSQL, schema "hangfire") -------------
    builder.Services.AddHangfire(cfg => cfg
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(
            o => o.UseNpgsqlConnection(connectionString),
            new PostgreSqlStorageOptions
            {
                SchemaName = "hangfire",
                QueuePollInterval = TimeSpan.FromSeconds(1),
                PrepareSchemaIfNecessary = true
            }));
    builder.Services.AddHangfireServer(o =>
    {
        o.ServerName = $"api-{Environment.MachineName}";
        o.Queues = HangfireNotificationScheduler.AllQueues; // high before low
        o.SchedulePollingInterval = TimeSpan.FromSeconds(1);
        o.WorkerCount = builder.Configuration.GetValue("Hangfire:WorkerCount", 10);
    });
    builder.Services.AddScoped<INotificationScheduler, HangfireNotificationScheduler>();
    builder.Services.AddScoped<NotificationDispatchJob>();
    builder.Services.AddScoped<OrphanReconcilerJob>();
    builder.Services.AddScoped<DeliveryPublisher>();

    // --- MassTransit / RabbitMQ: publishing to independent channel queues ----------------------
    var rabbit = builder.Configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>() ?? new RabbitMqOptions();
    builder.Services.AddMassTransit(x =>
    {
        x.UsingRabbitMq((context, cfg) =>
        {
            cfg.Host(rabbit.Host, rabbit.Port, rabbit.VirtualHost, h =>
            {
                h.Username(rabbit.Username);
                h.Password(rabbit.Password);
            });

            // Declare the channel queues from the publisher side as well (same arguments as the workers) and
            // bind them directly to the message-type exchange, so messages published before a worker has ever
            // started (or while it is down) are kept in its durable priority queue. RabbitMQ puts a message
            // into a queue only once, even if the worker adds a second binding path to the same queue.
            BindChannelQueue<EmailDeliveryRequested>(cfg, ChannelQueues.Email);
            BindChannelQueue<PushDeliveryRequested>(cfg, ChannelQueues.Push);
        });
    });
}

builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHealthChecks();

var app = builder.Build();

// "--migrate-only": used by the one-shot "migrator" container in docker-compose.
if (migrateOnly)
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
    app.Logger.LogInformation("Applying database migrations...");
    await db.Database.MigrateAsync();
    app.Logger.LogInformation("Database is up to date.");
    return;
}

app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<OrphanReconcilerJob>(
    OrphanReconcilerJob.RecurringJobId, job => job.RunAsync(CancellationToken.None), Cron.Minutely());

app.UseSwagger();
app.UseSwaggerUI();
app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    // Lab/demo setup: dashboard open to everyone (inside docker the requests are not "local").
    Authorization = [new AllowAllDashboardAuthorizationFilter()],
    DashboardTitle = "Notifications - Hangfire"
});

app.MapControllers();
app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();

static void BindChannelQueue<T>(IRabbitMqBusFactoryConfigurator cfg, string queueName) where T : class
{
    var messageExchange = cfg.MessageTopology.GetMessageTopology<T>().EntityName;
    cfg.Publish<T>(p => p.BindQueue(messageExchange, queueName,
        q => q.SetQueueArgument("x-max-priority", (int)ChannelQueues.MaxPriority)));
}

internal sealed class AllowAllDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context) => true;
}
