namespace Platform;

/// <summary>Plan limits, defined once (requirements: "single registry").</summary>
public static class Plans
{
    /// <summary>Name of the free plan (10 users).</summary>
    public const string Free = "Free";

    /// <summary>Most users (members plus pending invites) a plan allows. Null = unlimited.</summary>
    /// <param name="plan">The org's plan name, e.g. "Free".</param>
    public static int? MaxUsers(string plan) => plan == Free ? 10 : null;

    /// <summary>Drive storage per org in bytes (FR-17.9: Free 2 GB, Pro 50 GB, Business 200 GB proposed, owner to confirm).</summary>
    /// <param name="plan">The org's plan name.</param>
    public static long StorageQuotaBytes(string plan) => plan switch { Free => 2L, "Business" => 200L, _ => 50L } * 1024 * 1024 * 1024;

    /// <summary>Most custom fields per project (FR-3.6: Free 3, confirmed). Null = unlimited (Pro, Business).</summary>
    /// <param name="plan">The org's plan name.</param>
    public static int? MaxCustomFields(string plan) => plan == Free ? 3 : null;

    /// <summary>Largest single file (week-4 plan: 25 MB).</summary>
    public const long MaxFileBytes = 25L * 1024 * 1024;
}

public static class AppUrls
{
    /// <summary>Base URL of the SPA, for links in emails. Config key App:BaseUrl.</summary>
    /// <param name="config">App configuration to read App:BaseUrl from.</param>
    public static string Base(Microsoft.Extensions.Configuration.IConfiguration config) =>
        (config["App:BaseUrl"] ?? "http://localhost:4200").TrimEnd('/');
}
