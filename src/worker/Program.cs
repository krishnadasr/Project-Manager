using Comments;
using Files;
using Files.Infrastructure;
using Notifications;
using Orgs;
using Platform;
using Projects;
using Tickets;

// Host builder: configuration, services and logging.
var builder = Host.CreateApplicationBuilder(args);
// PostgreSQL connection string shared by every module.
var db = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("ConnectionStrings:Db is missing (user-secrets or Key Vault).");

// Module services expect it; outside a request it simply has no user.
builder.Services.AddHttpContextAccessor();
builder.Services.AddPlatform();
builder.Services.AddOrgsModule(db);
builder.Services.AddProjectsModule(db);
builder.Services.AddTicketsModule(db);
builder.Services.AddCommentsModule(db);
builder.Services.AddNotificationsModule(db);
builder.Services.AddFilesModule(db);
builder.Services.AddHostedService<OutboxWorker>();
builder.Services.AddHostedService<FileCleanupWorker>();
builder.Services.AddHostedService<Tickets.Application.HealthNightlyWorker>();
builder.Services.AddHostedService<HourlyJobsWorker>();
builder.Services.AddEmailQueueSender();

await builder.Build().RunAsync();
