using Platform;
using Projects;

var builder = Host.CreateApplicationBuilder(args);
var db = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("ConnectionStrings:Db is missing (user-secrets or Key Vault).");

builder.Services.AddSingleton<ITenantContext, NoTenantContext>();
builder.Services.AddProjectsModule(db);
builder.Services.AddHostedService<OutboxWorker>();

await builder.Build().RunAsync();

internal sealed partial class OutboxWorker(IServiceScopeFactory scopes, ILogger<OutboxWorker> log) : BackgroundService
{
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var handled = 0;
            try
            {
                using var scope = scopes.CreateScope();
                foreach (var ctx in scope.ServiceProvider.GetServices<ModuleDbContext>())
                {
                    foreach (var m in await OutboxProcessor.ProcessBatchAsync(ctx, 50, stoppingToken))
                    {
                        LogProcessed(ctx.Schema, m.Type, m.Id);
                        handled++;
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex);
            }

            if (handled == 0)
            {
                await Task.Delay(Idle, stoppingToken);
            }
        }
    }

    [LoggerMessage(LogLevel.Information, "Outbox {Schema}: processed {Type} {Id}")]
    private partial void LogProcessed(string schema, string type, Guid id);

    [LoggerMessage(LogLevel.Error, "Outbox poll failed")]
    private partial void LogFailed(Exception ex);
}
