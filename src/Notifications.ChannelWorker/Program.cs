using MassTransit;
using Notifications.ChannelWorker;
using Notifications.Contracts;
using Notifications.Core.Domain;
using Notifications.Core.Messaging;
using Notifications.Core.Persistence;

// A channel worker = a separate server instance serving exactly ONE channel (Worker:Channel = Email | Push).
// docker-compose runs it twice (email-worker, push-worker); each can be scaled out independently.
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
            // Durable priority queue: high-priority notifications overtake low-priority ones waiting in the queue.
            e.SetQueueArgument("x-max-priority", (int)ChannelQueues.MaxPriority);
            e.PrefetchCount = worker.PrefetchCount;
            e.ConcurrentMessageLimit = worker.ConcurrentMessageLimit;

            // Back-off between delivery attempts; the number of attempts is enforced by the consumer
            // (counter stored in the database, so it also survives restarts).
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
