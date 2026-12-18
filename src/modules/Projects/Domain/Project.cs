using Platform;

namespace Projects.Domain;

public sealed class Project : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public required string Key { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record ProjectCreated(Guid ProjectId, Guid OrgId, string Key);
