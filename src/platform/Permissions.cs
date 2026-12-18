namespace Platform;

public enum OrgRole
{
    Owner,
    Admin,
    Member,
    Guest,
}

public enum ProjectRole
{
    ProjectManager,
    TeamLead,
    Developer,
    Tester,
    Viewer,
}

/// <summary>
/// THE permission table (requirements, "Roles and permissions"). The API checks permission names, never role names.
/// The SPA reads the same table from GET /api/permissions and only hides buttons.
/// </summary>
public static class Permissions
{
    // Org level
    public const string OrgMembersView = "org.members.view";
    public const string OrgMembersInvite = "org.members.invite";
    public const string OrgMembersManage = "org.members.manage";
    public const string ProjectCreate = "project.create";
    public const string ProjectViewAll = "project.view.all";
    public const string ProjectDeleteForGood = "project.delete";

    // Project level
    public const string ProjectView = "project.view";
    public const string ProjectSettingsEdit = "project.settings.edit";
    public const string ProjectMembersManage = "project.members.manage";
    public const string ProjectArchive = "project.archive";
    public const string TicketCreate = "ticket.create";
    public const string TicketEdit = "ticket.edit";
    public const string TicketAssignAny = "ticket.assign.any";
    public const string TicketAssignSelf = "ticket.assign.self";
    public const string TicketTransitionAny = "ticket.transition.any";
    public const string TicketTransitionOwn = "ticket.transition.own";
    public const string TicketDelete = "ticket.delete";
    public const string TicketQa = "ticket.qa";

    public static readonly IReadOnlyDictionary<OrgRole, string[]> Org = new Dictionary<OrgRole, string[]>
    {
        [OrgRole.Owner] = [OrgMembersView, OrgMembersInvite, OrgMembersManage, ProjectCreate, ProjectViewAll, ProjectDeleteForGood],
        [OrgRole.Admin] = [OrgMembersView, OrgMembersInvite, OrgMembersManage, ProjectCreate, ProjectViewAll],
        // shortcut: "if the org allows it" has no org setting yet; Members may create projects (DECISIONS #28).
        [OrgRole.Member] = [OrgMembersView, ProjectCreate],
        [OrgRole.Guest] = [],
    };

    private static readonly string[] Write =
        [ProjectSettingsEdit, ProjectMembersManage, ProjectArchive, TicketCreate, TicketEdit, TicketAssignAny, TicketAssignSelf, TicketTransitionAny, TicketTransitionOwn, TicketDelete, TicketQa];

    public static readonly IReadOnlyDictionary<ProjectRole, string[]> Project = new Dictionary<ProjectRole, string[]>
    {
        [ProjectRole.ProjectManager] = [ProjectView, .. Write],
        [ProjectRole.TeamLead] = [ProjectView, TicketCreate, TicketEdit, TicketAssignAny, TicketAssignSelf, TicketTransitionAny, TicketDelete, TicketQa],
        [ProjectRole.Developer] = [ProjectView, TicketCreate, TicketEdit, TicketAssignSelf, TicketTransitionOwn],
        [ProjectRole.Tester] = [ProjectView, TicketCreate, TicketEdit, TicketAssignSelf, TicketTransitionOwn, TicketQa],
        [ProjectRole.Viewer] = [ProjectView],
    };

    /// <summary>True when the org role includes the permission.</summary>
    /// <param name="role">The user's org role (null = not a member).</param>
    /// <param name="permission">An org permission name.</param>
    public static bool OrgHas(OrgRole? role, string permission) => role is { } r && Org[r].Contains(permission);

    /// <summary>
    /// Effective project permissions. Owner/Admin get everything; others get their project role;
    /// a Member who isn't in an org-visible project may only view; archived projects keep view + restore only.
    /// </summary>
    /// <param name="orgRole">The user's org role.</param>
    /// <param name="projectRole">Their role in the project, if they are a member.</param>
    /// <param name="orgVisible">True when the whole org can see the project.</param>
    /// <param name="archived">True when the project is archived.</param>
    public static IReadOnlySet<string> ForProject(OrgRole orgRole, ProjectRole? projectRole, bool orgVisible, bool archived)
    {
        var set = orgRole is OrgRole.Owner or OrgRole.Admin
            ? new HashSet<string>([ProjectView, .. Write])
            : projectRole is { } pr ? new HashSet<string>(Project[pr])
            : orgRole == OrgRole.Member && orgVisible ? [ProjectView]
            : [];

        if (archived)
        {
            set.IntersectWith([ProjectView, ProjectArchive]);
        }

        return set;
    }
}
