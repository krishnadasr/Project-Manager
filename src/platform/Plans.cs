namespace Platform;

/// <summary>Plan limits, defined once (requirements: "single registry").</summary>
public static class Plans
{
    public const string Free = "Free";

    /// <summary>Members plus pending invites. Null = unlimited.</summary>
    public static int? MaxUsers(string plan) => plan == Free ? 10 : null;
}

public static class AppUrls
{
    /// <summary>Base URL of the SPA, for links in emails. Config key App:BaseUrl.</summary>
    public static string Base(Microsoft.Extensions.Configuration.IConfiguration config) =>
        (config["App:BaseUrl"] ?? "http://localhost:4200").TrimEnd('/');
}
