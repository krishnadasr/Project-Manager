using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.Tests;

public sealed class EmailSenderTests
{
    private static IEmailSender Resolve(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddPlatform();
        return services.BuildServiceProvider().GetRequiredService<IEmailSender>();
    }

    [Fact]
    public void Smtp_host_set_uses_the_smtp_sender() =>
        Assert.IsType<SmtpEmailSender>(Resolve(new() { ["Email:Smtp:Host"] = "smtp.example.test", ["Email:Smtp:From"] = "noreply@example.test" }));

    [Fact]
    public void No_smtp_host_keeps_the_log_sender() =>
        Assert.IsType<LogEmailSender>(Resolve(new() { ["Email:Smtp:Host"] = "" }));
}
