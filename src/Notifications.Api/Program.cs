using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notifications.Api.Services;
using Notifications.Core.Persistence;
using Notifications.Core.Scheduling;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddNotificationsDb(builder.Configuration);
builder.Services.Configure<QuietHoursOptions>(builder.Configuration.GetSection(QuietHoursOptions.SectionName));
builder.Services.AddSingleton(sp => new QuietHoursPolicy(sp.GetRequiredService<IOptions<QuietHoursOptions>>().Value));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<NotificationService>();

builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHealthChecks();

var app = builder.Build();

// "--migrate-only": used by the one-shot "migrator" container in docker-compose.
if (args.Contains("--migrate-only"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
    app.Logger.LogInformation("Applying database migrations...");
    await db.Database.MigrateAsync();
    app.Logger.LogInformation("Database is up to date.");
    return;
}

app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();
app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();
