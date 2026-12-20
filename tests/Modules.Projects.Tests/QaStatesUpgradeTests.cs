using Projects.Domain;
using Projects.Infrastructure;

namespace Modules.Projects.Tests;

/// <summary>Week 9 FR-14.4: existing workflows get Reopened, In QA and Verified only where Ready for QA exists.</summary>
public sealed class QaStatesUpgradeTests
{
    private static List<WorkflowStatus> Flow(params (string Name, StatusCategory Category)[] statuses) =>
        [.. statuses.Select((s, i) => new WorkflowStatus { ProjectId = Guid.Empty, Name = s.Name, Category = s.Category, Position = i })];

    [Fact]
    public void Old_scrum_workflow_gets_the_three_states_in_place_and_custom_statuses_keep_their_order()
    {
        var flow = Flow(("Backlog", StatusCategory.ToDo), ("Doing", StatusCategory.InProgress), ("Ready for QA", StatusCategory.InProgress), ("Shipped", StatusCategory.Done));
        var added = QaStatesUpgrade.Plan(flow, Guid.Empty);

        Assert.Equal(["In QA", "Verified", "Reopened"], added!.Select(s => s.Name));
        Assert.Equal(["Backlog", "Reopened", "Doing", "Ready for QA", "In QA", "Verified", "Shipped"], flow.Select(s => s.Name));
        Assert.Equal(Enumerable.Range(0, 7), flow.Select(s => s.Position));
        Assert.Null(QaStatesUpgrade.Plan(flow, Guid.Empty)); // second run: nothing to add
    }

    [Fact]
    public void Workflow_without_Ready_for_QA_is_skipped()
    {
        Assert.Null(QaStatesUpgrade.Plan(Flow(("To do", StatusCategory.ToDo), ("Done", StatusCategory.Done)), Guid.Empty));
    }
}
