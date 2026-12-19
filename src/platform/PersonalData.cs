namespace Platform;

/// <summary>
/// One module's share of a user's personal data (privacy: "Download my data" and "Delete account").
/// Keyed by user id, across every org the user belongs to: the one place that deliberately reads past the org filter.
/// </summary>
public interface IPersonalData
{
    /// <summary>Section name in the export file, e.g. "comments".</summary>
    string Section { get; }

    /// <summary>The user's own rows in this module, as plain JSON-ready objects.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<object> ExportAsync(Guid userId, CancellationToken ct);

    /// <summary>Removes the user's personal rows and replaces their name on shared work (tickets, comments, files stay with the org).</summary>
    /// <param name="userId">The user being deleted.</param>
    /// <param name="ct">Cancels the work.</param>
    Task EraseAsync(Guid userId, CancellationToken ct);
}

/// <summary>Shared values for account deletion.</summary>
public static class PersonalData
{
    /// <summary>Name shown on shared work once its author deleted their account.</summary>
    public const string DeletedName = "Deleted user";
}
