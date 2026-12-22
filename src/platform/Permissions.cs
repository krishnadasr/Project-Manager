namespace Platform;

public enum OrgRole
{
    /// <summary>Full control, including deleting projects for good.</summary>
    Owner,
    /// <summary>Manages members and every project.</summary>
    Admin,
    /// <summary>Regular member: sees org-visible projects, works in their own.</summary>
    Member,
    /// <summary>Sees only projects they are added to.</summary>
    Guest,
}

public enum ProjectRole
{
    /// <summary>Runs the project: settings, members, workflow.</summary>
    ProjectManager,
    /// <summary>Assigns and moves any ticket, runs QA.</summary>
    TeamLead,
    /// <summary>Works on tickets; moves only their own.</summary>
    Developer,
    /// <summary>Like Developer, plus QA pass/fail.</summary>
    Tester,
    /// <summary>Read-only.</summary>
    Viewer,
}

/// <summary>
/// THE permission table (requirements, "Roles and permissions"). The API checks permission names, never role names.
/// The SPA reads the same table from GET /api/permissions and only hides buttons.
/// </summary>
public static class Permissions
{
    // Org level
    /// <summary>See the org member list.</summary>
    public const string OrgMembersView = "org.members.view";
    /// <summary>Invite people to the org.</summary>
    public const string OrgMembersInvite = "org.members.invite";
    /// <summary>Change members' roles and manager lines.</summary>
    public const string OrgMembersManage = "org.members.manage";
    /// <summary>Open the Admin console: org settings, teams, security, audit log, import and export (FR-12).</summary>
    public const string OrgAdmin = "org.admin";
    /// <summary>Create projects.</summary>
    public const string ProjectCreate = "project.create";
    /// <summary>See every project, even private ones.</summary>
    public const string ProjectViewAll = "project.view.all";
    /// <summary>Delete an archived project for good.</summary>
    public const string ProjectDeleteForGood = "project.delete";

    // Project level
    /// <summary>Open the project.</summary>
    public const string ProjectView = "project.view";
    /// <summary>Edit project settings and workflow.</summary>
    public const string ProjectSettingsEdit = "project.settings.edit";
    /// <summary>Add, remove and change project members.</summary>
    public const string ProjectMembersManage = "project.members.manage";
    /// <summary>Archive and restore the project.</summary>
    public const string ProjectArchive = "project.archive";
    /// <summary>Create tickets.</summary>
    public const string TicketCreate = "ticket.create";
    /// <summary>Edit ticket fields and comment.</summary>
    public const string TicketEdit = "ticket.edit";
    /// <summary>Assign tickets to anyone in the project.</summary>
    public const string TicketAssignAny = "ticket.assign.any";
    /// <summary>Assign tickets to yourself.</summary>
    public const string TicketAssignSelf = "ticket.assign.self";
    /// <summary>Move any ticket between statuses.</summary>
    public const string TicketTransitionAny = "ticket.transition.any";
    /// <summary>Move tickets assigned to you.</summary>
    public const string TicketTransitionOwn = "ticket.transition.own";
    /// <summary>Delete tickets.</summary>
    public const string TicketDelete = "ticket.delete";
    /// <summary>Pass or fail tickets in QA.</summary>
    public const string TicketQa = "ticket.qa";
    /// <summary>Plan sprints: create, edit, start, complete, move tickets in and out (canvas: Team Lead and PM plan sprints).</summary>
    public const string SprintManage = "sprint.manage";
    /// <summary>Upload files, attach them to tickets, make and rename folders; rename, move and delete your own files (FR-17.8).</summary>
    public const string FileUpload = "file.upload";
    /// <summary>Rename, move and delete anyone's files and folders (FR-17.8: PM and Team Lead).</summary>
    public const string FileDeleteAny = "file.delete.any";
    /// <summary>Edit and delete anyone's time entries (week-5 plan: the PM).</summary>
    public const string TimeEditAny = "time.edit.any";
    /// <summary>Create and edit test cases, suites and runs, record results, file bugs from failures (FR-14: Tester, Team Lead, PM).</summary>
    public const string QaManage = "qa.manage";

    /// <summary>Permissions each org role has.</summary>
    public static readonly IReadOnlyDictionary<OrgRole, string[]> Org = new Dictionary<OrgRole, string[]>
    {
        [OrgRole.Owner] = [OrgMembersView, OrgMembersInvite, OrgMembersManage, OrgAdmin, ProjectCreate, ProjectViewAll, ProjectDeleteForGood],
        [OrgRole.Admin] = [OrgMembersView, OrgMembersInvite, OrgMembersManage, OrgAdmin, ProjectCreate, ProjectViewAll],
        // shortcut: "if the org allows it" has no org setting yet; Members may create projects (DECISIONS #28).
        [OrgRole.Member] = [OrgMembersView, ProjectCreate],
        [OrgRole.Guest] = [],
    };

    /// <summary>Every project permission that changes something.</summary>
    private static readonly string[] Write =
        [ProjectSettingsEdit, ProjectMembersManage, ProjectArchive, TicketCreate, TicketEdit, TicketAssignAny, TicketAssignSelf, TicketTransitionAny, TicketTransitionOwn, TicketDelete, TicketQa, SprintManage, FileUpload, FileDeleteAny, TimeEditAny, QaManage];

    /// <summary>Permissions each project role has.</summary>
    public static readonly IReadOnlyDictionary<ProjectRole, string[]> Project = new Dictionary<ProjectRole, string[]>
    {
        [ProjectRole.ProjectManager] = [ProjectView, .. Write],
        [ProjectRole.TeamLead] = [ProjectView, TicketCreate, TicketEdit, TicketAssignAny, TicketAssignSelf, TicketTransitionAny, TicketDelete, TicketQa, SprintManage, FileUpload, FileDeleteAny, QaManage],
        [ProjectRole.Developer] = [ProjectView, TicketCreate, TicketEdit, TicketAssignSelf, TicketTransitionOwn, FileUpload],
        [ProjectRole.Tester] = [ProjectView, TicketCreate, TicketEdit, TicketAssignSelf, TicketTransitionOwn, TicketQa, FileUpload, QaManage],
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
