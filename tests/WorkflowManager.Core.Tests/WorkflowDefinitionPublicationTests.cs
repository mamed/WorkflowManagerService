using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The lifecycle of a definition of a custom workflow (§2.1): the draft, the four eyes
/// of the publication, the hash and the immutability.
/// </summary>
public class WorkflowDefinitionPublicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static WorkflowDefinition ADraft(params WorkflowActivity[] activities) =>
        WorkflowDefinition.Draft(
            "The definition",
            activities.Length == 0
                ? [WorkflowActivity.Create("Timer", "the wait")]
                : activities,
            "the-author",
            "tenant-1",
            Now);

    [Fact]
    public void A_draft_carries_its_activities_and_the_hash_of_its_content()
    {
        var definition = ADraft(WorkflowActivity.Create("FlowDecision", "the branch"));

        Assert.Equal(WorkflowDefinitionStatus.Draft, definition.Status);
        Assert.Single(definition.Activities);
        Assert.Equal("the-author", definition.Author);
        Assert.Equal(64, definition.ContentSha256.Length);
        Assert.False(definition.IsActive);
    }

    [Fact]
    public void A_draft_that_carries_an_activity_the_baseline_forbids_is_refused()
    {
        var refusal = Assert.Throws<WorkflowActivityNotAllowedException>(() =>
            ADraft(WorkflowActivity.Create("HttpRequest", "the call")));

        Assert.Contains("HttpRequest", refusal.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_that_carries_an_expression_that_may_not_run_is_refused()
    {
        var refusal = Assert.Throws<WorkflowActivityNotAllowedException>(() =>
            ADraft(WorkflowActivity.Create("FlowDecision", "the branch", "File.ReadAllText(\"/etc/passwd\")")));

        Assert.Contains("the branch", refusal.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_that_names_no_activity_keeps_the_activities_of_the_draft()
    {
        var definition = ADraft();

        var before = definition.ContentSha256;

        definition.EditDraft(null, "Another name");

        Assert.Single(definition.Activities);
        Assert.Equal("Another name", definition.Name);

        // The name is part of the content, so the hash moved with it.
        Assert.NotEqual(before, definition.ContentSha256);
    }

    [Fact]
    public void The_hash_of_a_draft_does_not_move_when_the_name_is_trimmed()
    {
        // The hash is computed over the **canonical** form of the content — the name
        // that is trimmed — so a caller that holds the hash the platform handed out at
        // the creation holds it after the first change of the draft as well. A hash
        // that moved on a change that changes nothing would refuse a write of a caller
        // that holds the current content.
        var definition = WorkflowDefinition.Draft(
            "  The definition  ",
            [WorkflowActivity.Create("Timer", "the wait")],
            "the-author",
            "tenant-1",
            Now);

        var before = definition.ContentSha256;

        definition.EditDraft(null, "The definition");

        Assert.Equal(before, definition.ContentSha256);
    }

    [Fact]
    public void A_change_that_names_no_activity_keeps_the_hash_of_the_draft()
    {
        var definition = ADraft();

        var before = definition.ContentSha256;

        definition.EditDraft(null);

        Assert.Equal(before, definition.ContentSha256);
    }

    [Fact]
    public void A_change_of_a_draft_does_not_move_the_moment_of_the_creation()
    {
        var definition = ADraft();

        definition.EditDraft([WorkflowActivity.Create("Timer", "another wait")]);

        Assert.Equal(Now, definition.CreatedAtUtc);
    }

    [Fact]
    public void A_write_that_edits_a_draft_that_moved_is_refused()
    {
        var definition = ADraft();

        var held = definition.ContentSha256;

        // Somebody else changed the draft in the meantime.
        definition.EditDraft([WorkflowActivity.Create("Timer", "another wait")]);

        var refusal = Assert.Throws<WorkflowContentChangedException>(() =>
            definition.EnsureContentIs(held));

        Assert.Equal(held, refusal.ExpectedSha256);
        Assert.Equal(definition.ContentSha256, refusal.ActualSha256);
    }

    [Fact]
    public void A_write_that_holds_the_hash_of_the_content_is_accepted()
    {
        var definition = ADraft();

        definition.EnsureContentIs(definition.ContentSha256);

        // A caller that holds no hash writes the definition it holds: the precondition
        // is the caller's business.
        definition.EnsureContentIs(null);
    }

    [Fact]
    public void A_draft_that_waits_for_the_approval_may_not_be_written()
    {
        var definition = ADraft();

        definition.SubmitForApproval("the-author", Now);

        Assert.Throws<DomainConflictException>(() =>
            definition.EditDraft([WorkflowActivity.Create("Timer", "the wait")]));
    }

    [Fact]
    public void Only_the_author_of_a_definition_may_submit_it()
    {
        var definition = ADraft();

        // Somebody else submits the draft of the author, and then approves it: the
        // publication would have one eye and not two.
        var refusal = Assert.Throws<DomainConflictException>(() =>
            definition.SubmitForApproval("somebody-else", Now));

        Assert.Contains("two eyes", refusal.Message, StringComparison.Ordinal);

        // The draft did not move: it is still a draft.
        Assert.Equal(WorkflowDefinitionStatus.Draft, definition.Status);
    }

    [Fact]
    public void The_author_of_a_definition_may_not_approve_it()
    {
        var definition = ADraft();

        definition.SubmitForApproval("the-author", Now);

        var refusal = Assert.Throws<DomainConflictException>(() =>
            definition.Approve("THE-AUTHOR", Now));

        Assert.Contains("two eyes", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_published_definition_is_active_and_hashed()
    {
        var definition = ADraft();

        definition.SubmitForApproval("the-author", Now);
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

        definition.SubmitForApproval("the-author", Now);
        definition.Approve("the-approver", Now);

        Assert.Throws<DomainConflictException>(() =>
            definition.EditDraft([WorkflowActivity.Create("Timer", "the wait")]));
    }

    [Fact]
    public void A_refused_definition_is_a_draft_again_and_keeps_the_reason()
    {
        var definition = ADraft();

        definition.SubmitForApproval("the-author", Now);
        definition.Refuse("The wait is too long.");

        Assert.Equal(WorkflowDefinitionStatus.Draft, definition.Status);
        Assert.Equal("The wait is too long.", definition.Publication.RefusalReason);
    }

    [Fact]
    public void A_refusal_does_not_move_the_moment_of_the_creation()
    {
        var definition = ADraft();

        definition.SubmitForApproval("the-author", Now);
        definition.Refuse("The wait is too long.");

        Assert.Equal(Now, definition.CreatedAtUtc);
    }

    [Fact]
    public void The_hash_of_a_definition_is_the_hash_of_its_content()
    {
        var activities = new[] { WorkflowActivity.Create("FlowDecision", "the branch") };

        var first = ADraft(activities);
        var second = ADraft(activities);

        Assert.Equal(first.ContentSha256, second.ContentSha256);
    }

    [Fact]
    public void A_definition_that_carries_other_activities_has_another_hash()
    {
        var first = ADraft(WorkflowActivity.Create("Timer", "the wait"));
        var second = ADraft(WorkflowActivity.Create("FlowDecision", "the branch"));

        Assert.NotEqual(first.ContentSha256, second.ContentSha256);
    }

    [Fact]
    public void A_deprecated_definition_is_not_active_any_more()
    {
        var definition = ADraft();

        definition.SubmitForApproval("the-author", Now);
        definition.Approve("the-approver", Now);
        definition.Deprecate();

        Assert.Equal(WorkflowDefinitionStatus.Deprecated, definition.Status);
        Assert.False(definition.IsActive);
    }

    [Fact]
    public void A_state_the_platform_does_not_know_is_named()
    {
        var refusal = Assert.Throws<WorkflowDefinitionStatusException>(() =>
            "written-by-something-else".ToStatus());

        Assert.Equal("written-by-something-else", refusal.Value);
    }

    [Fact]
    public void A_row_that_is_not_active_reads_as_deprecated()
    {
        // A row that was written before the envelope existed carries the flag and not
        // the state, and the state and the flag are one fact: a definition that is not
        // active reads as **deprecated** and not as an active definition that cannot be
        // started.
        var definition = WorkflowDefinition.Restore(
            Guid.NewGuid(),
            "the-key",
            1,
            "The definition",
            "the description",
            "{}",
            isActive: false,
            "tenant-1",
            Now);

        Assert.Equal(WorkflowDefinitionStatus.Deprecated, definition.Status);
    }

    [Fact]
    public void A_row_that_is_active_reads_as_active()
    {
        // The reconciliation of the flag and of the state touches the rows that are not
        // active and nothing else.
        var definition = WorkflowDefinition.Restore(
            Guid.NewGuid(),
            "the-key",
            1,
            "The definition",
            "the description",
            "{}",
            isActive: true,
            "tenant-1",
            Now);

        Assert.Equal(WorkflowDefinitionStatus.Active, definition.Status);
    }

    [Fact]
    public void The_author_is_stored_trimmed_and_the_four_eyes_still_hold()
    {
        // The author is stored trimmed, and the comparison of the four eyes compares
        // the trimmed names: an author that is stored with the spaces around it would
        // not be the author of the draft, and the approver would be able to approve
        // his own definition.
        var definition = WorkflowDefinition.Draft(
            "The definition",
            [WorkflowActivity.Create("Timer", "the wait")],
            "  user-1  ",
            "tenant-1",
            Now);

        // The author of the draft is "user-1", trimmed: the submission is his.
        definition.SubmitForApproval("user-1", Now);

        var refusal = Assert.Throws<DomainConflictException>(() => definition.Approve("user-1", Now));

        Assert.Contains("two eyes", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_refusal_names_the_place_the_activity_stands_at()
    {
        // A definition of ten activities is read by the operator, and a refusal that
        // names no place sends him looking for the activity that was the problem.
        var refusal = Assert.Throws<WorkflowActivityNotAllowedException>(() =>
            ADraft(
                WorkflowActivity.Create("FlowDecision", "the branch"),
                WorkflowActivity.Create("HttpRequest", "the call")));

        Assert.Equal(1, refusal.Index);
    }

}
