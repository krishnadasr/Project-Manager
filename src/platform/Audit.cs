namespace Platform;

/// <summary>Audit log actions (FR-12.2). The text is stored and shown as is, so never rename one.</summary>
public static class AuditActions
{
    /// <summary>Signed in (password, or password + second step).</summary>
    public const string SignIn = "Signed in";
    /// <summary>Wrong password, locked out, or not allowed.</summary>
    public const string SignInFailed = "Sign-in failed";
    /// <summary>Wrong or used second-step code.</summary>
    public const string TwoFactorFailed = "Two-factor code failed";
    /// <summary>Two-factor turned on.</summary>
    public const string TwoFactorOn = "Turned on two-factor";
    /// <summary>Two-factor turned off by its owner.</summary>
    public const string TwoFactorOff = "Turned off two-factor";
    /// <summary>Google or Microsoft sign-in connected to an account.</summary>
    public const string LoginConnected = "Connected a sign-in";
    /// <summary>Google or Microsoft sign-in removed.</summary>
    public const string LoginDisconnected = "Disconnected a sign-in";
    /// <summary>An admin reset someone's two-factor.</summary>
    public const string TwoFactorReset = "Reset two-factor";
    /// <summary>The org's two-factor rule changed.</summary>
    public const string TwoFactorRule = "Changed the two-factor rule";
    /// <summary>Password changed.</summary>
    public const string PasswordChanged = "Changed password";
    /// <summary>Org role changed.</summary>
    public const string RoleChanged = "Changed role";
    /// <summary>Project role or seat changed.</summary>
    public const string ProjectRoleChanged = "Changed project role";
    /// <summary>Someone was invited.</summary>
    public const string Invited = "Invited";
    /// <summary>A pending invite was cancelled.</summary>
    public const string InviteCancelled = "Cancelled invite";
    /// <summary>Member deactivated.</summary>
    public const string Deactivated = "Deactivated";
    /// <summary>Member reactivated.</summary>
    public const string Reactivated = "Reactivated";
    /// <summary>Org settings changed.</summary>
    public const string SettingsChanged = "Changed organization settings";
    /// <summary>Project deleted for good.</summary>
    public const string ProjectDeleted = "Deleted project";
    /// <summary>File moved to the trash.</summary>
    public const string FileDeleted = "Deleted file";
    /// <summary>Custom field deleted.</summary>
    public const string FieldDeleted = "Deleted field";
    /// <summary>Data exported.</summary>
    public const string Exported = "Exported";
    /// <summary>Tickets imported.</summary>
    public const string Imported = "Imported";
    /// <summary>An import was undone.</summary>
    public const string ImportUndone = "Undid import";
    /// <summary>An integration was connected.</summary>
    public const string IntegrationConnected = "Connected integration";
}

/// <summary>Append-only audit log of the current org. The database refuses updates and deletes (see the Orgs migration).</summary>
public interface IAuditLog
{
    /// <summary>Records what happened; who, IP and browser come from the request.</summary>
    /// <param name="action">One of <see cref="AuditActions"/>.</param>
    /// <param name="target">What it was done to (a project, file or email); people go in <paramref name="targetUserId"/>.</param>
    /// <param name="detail">More, e.g. "Member to Org Admin".</param>
    /// <param name="targetUserId">The person it was done to. Names are looked up when read, so erased accounts leave no name behind.</param>
    /// <param name="ct">Cancels the write.</param>
    Task WriteAsync(string action, string? target = null, string? detail = null, Guid? targetUserId = null, CancellationToken ct = default);

    /// <summary>Records something a person did before a session exists (sign-in), in their org.</summary>
    /// <param name="orgId">The org.</param>
    /// <param name="userId">The person.</param>
    /// <param name="action">One of <see cref="AuditActions"/>.</param>
    /// <param name="detail">More.</param>
    /// <param name="ct">Cancels the write.</param>
    Task WriteAsAsync(Guid orgId, Guid userId, string action, string? detail = null, CancellationToken ct = default);
}
