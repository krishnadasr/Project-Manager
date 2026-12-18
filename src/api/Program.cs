using Microsoft.EntityFrameworkCore;
using Platform;
using Projects;

var builder = WebApplication.CreateBuilder(args);
var db = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("ConnectionStrings:Db is missing (user-secrets or Key Vault).");

builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddProjectsModule(db);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    foreach (var ctx in scope.ServiceProvider.GetServices<ModuleDbContext>())
    {
        await ctx.Database.MigrateAsync();
    }
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", brand = Brand.Name }));

await app.RunAsync();

public partial class Program;
