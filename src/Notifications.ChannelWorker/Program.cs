using MassTransit;
using Notifications.ChannelWorker;
using Notifications.Contracts;
using Notifications.Core.Domain;
using Notifications.Core.Messaging;
using Notifications.Core.Persistence;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<WorkerOptions>(builder.Configuration.GetSection(WorkerOptions.SectionName));
builder.Services.PostConfigure<WorkerOptions>(o =>
{
    if (o.RetryIntervalsSeconds.Length == 0) o.RetryIntervalsSeconds = [2, 5, 10];
});
builder.Services.Configure<SimulationOptions>(builder.Configuration.GetSection(SimulationOptions.SectionName));
builder.Services.AddNotificationsDb(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DeliverySimulator>();

var worker = builder.Configuration.GetSection(WorkerOptions.SectionName).Get<WorkerOptions>() ?? new WorkerOptions();
var rabbit = builder.Configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>() ?? new RabbitMqOptions();
if (worker.RetryIntervalsSeconds.Length == 0) worker.RetryIntervalsSeconds = [2, 5, 10];
var queueName =worker.Channel == NotificationChannel.Email ? ChannelQueues.Email : ChannelQueues.Push;

builder.Services.AddMassTransit(x =>
{
    if (worker.Channel == NotificationChannel.Email) x.AddConsumer<EmailDeliveryConsumer>();
    else x.AddConsumer<PushDeliveryConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(rabbit.Host, rabbit.Port, rabbit.VirtualHost, h =>
        {
            h.Username(rabbit.Username);
            h.Password(rabbit.Password);
        });

        cfg.ReceiveEndpoint(queueName, e =>
        {
            e.SetQueueArgument("x-max-priority", (int)ChannelQueues.MaxPriority);
            e.PrefetchCount = worker.PrefetchCount;
            e.ConcurrentMessageLimit = worker.ConcurrentMessageLimit;

            e.UseMessageRetry(r => r.Intervals(worker.RetryIntervalsSeconds.Select(s => TimeSpan.FromSeconds(s)).ToArray()));

            if (worker.Channel == NotificationChannel.Email) e.ConfigureConsumer<EmailDeliveryConsumer>(context);
            else e.ConfigureConsumer<PushDeliveryConsumer>(context);
        });
    });
});

var host = builder.Build();

host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ChannelWorker").LogInformation(
    "Channel worker starting: channel={Channel}, queue={Queue}, instance={Instance}, maxAttempts={MaxAttempts}",
    worker.Channel, queueName, WorkerIdentity.Name(worker), worker.MaxAttempts);

host.Run();
