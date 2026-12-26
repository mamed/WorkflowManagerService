using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The lifecycle of a definition of a custom workflow (§2.1): the draft, the four eyes
/// of the publication, the hash and the immutability.
/// </summary>
public class WorkflowDefinitionPublicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static WorkflowDefinition ADraft() =>
        WorkflowDefinition.Create(
            "the-key",
            1,
            "The definition",
            "The description",
            "{}",
            "tenant-1",
            Now);

    [Fact]
    public void A_draft_carries_its_activities_and_the_hash_of_its_content()
    {
        var definition = ADraft();

        definition.Draft(
            [WorkflowActivity.Create("FlowDecision", "the branch")],
            "the-author",
            Now);

        Assert.Equal(WorkflowDefinitionStatus.Draft, definition.Status);
        Assert.Single(definition.Activities);
        Assert.Equal("the-author", definition.Author);
        Assert.Equal(64, definition.ContentSha256.Length);
        Assert.False(definition.IsActive);
    }

    [Fact]
    public void A_draft_that_carries_an_activity_the_baseline_forbids_is_refused()
    {
        var definition = ADraft();

        var refusal = Assert.Throws<WorkflowActivityNotAllowedException>(() =>
            definition.Draft(
                [WorkflowActivity.Create("HttpRequest", "the call")],
                "the-author",
                Now));

        Assert.Contains("HttpRequest", refusal.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_that_waits_for_the_approval_may_not_be_written()
    {
        var definition = ADraft();

        definition.Draft([WorkflowActivity.Create("Timer", "the wait")], "the-author", Now);
        definition.SubmitForApproval(Now);

        Assert.Throws<DomainConflictException>(() =>
            definition.EditDraft([WorkflowActivity.Create("Timer", "the wait")], Now));
    }

    [Fact]
    public void The_author_of_a_definition_may_not_approve_it()
    {
        var definition = ADraft();

        definition.Draft([WorkflowActivity.Create("Timer", "the wait")], "the-author", Now);
        definition.SubmitForApproval(Now);

        var refusal = Assert.Throws<DomainConflictException>(() =>
            definition.Approve("THE-AUTHOR", Now));

        Assert.Contains("two eyes", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_published_definition_is_active_and_hashed()
    {
        var definition = ADraft();

        definition.Draft([WorkflowActivity.Create("Timer", "the wait")], "the-author", Now);
        definition.SubmitForApproval(Now);
        definition.Approve("the-approver", Now);

        Assert.Equal(WorkflowDefinitionStatus.Active, definition.Status);
        Assert.True(definition.IsActive);
        Assert.Equal("the-approver", definition.Publication.ApprovedBy);
        Assert.Equal(Now, definition.Publication.ApprovedAtUtc);
    }

    [Fact]
    public void A_published_definition_may_not_be_written()
    {
        var definition = ADraft();

        definition.Draft([WorkflowActivity.Create("Timer", "the wait")], "the-author", Now);
        definition.SubmitForApproval(Now);
        definition.Approve("the-approver", Now);

        Assert.Throws<DomainConflictException>(() =>
            definition.EditDraft([WorkflowActivity.Create("Timer", "the wait")], Now));
    }

    [Fact]
    public void A_refused_definition_is_a_draft_again_and_keeps_the_reason()
    {
        var definition = ADraft();

        definition.Draft([WorkflowActivity.Create("Timer", "the wait")], "the-author", Now);
        definition.SubmitForApproval(Now);
        definition.Refuse("The wait is too long.", Now);

        Assert.Equal(WorkflowDefinitionStatus.Draft, definition.Status);
        Assert.Equal("The wait is too long.", definition.Publication.RefusalReason);
    }

    [Fact]
    public void The_hash_of_a_definition_is_the_hash_of_its_content()
    {
        var first = ADraft();
        var second = ADraft();

        var activities = new[] { WorkflowActivity.Create("FlowDecision", "the branch") };

        first.Draft(activities, "the-author", Now);
        second.Draft(activities, "the-author", Now);

        Assert.Equal(first.ContentSha256, second.ContentSha256);
    }

    [Fact]
    public void A_definition_that_carries_other_activities_has_another_hash()
    {
        var first = ADraft();
        var second = ADraft();

        first.Draft([WorkflowActivity.Create("Timer", "the wait")], "the-author", Now);
        second.Draft([WorkflowActivity.Create("FlowDecision", "the branch")], "the-author", Now);

        Assert.NotEqual(first.ContentSha256, second.ContentSha256);
    }

    [Fact]
    public void A_deprecated_definition_is_not_active_any_more()
    {
        var definition = ADraft();

        definition.Draft([WorkflowActivity.Create("Timer", "the wait")], "the-author", Now);
        definition.SubmitForApproval(Now);
        definition.Approve("the-approver", Now);
        definition.Deprecate();

        Assert.Equal(WorkflowDefinitionStatus.Deprecated, definition.Status);
        Assert.False(definition.IsActive);
    }
}
