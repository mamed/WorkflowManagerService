using WorkflowManager.Core.GraphSpecs;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The GraphSpec templates of the AI (D6): the authoring of them, the four eyes of their
/// approval and the versions of them.
/// </summary>
public class GraphSpecTemplateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_drafted_template_goes_to_the_review()
    {
        var template = GraphSpecTemplate.Create(
            "tenant-1",
            GraphSpecCatalogue.TheIntakeTemplate,
            "graph: intake",
            "author-1",
            Now);

        Assert.Equal(1, template.Version);
        Assert.Equal(GraphSpecTemplateStatus.InReview, template.Status);
        Assert.Equal("author-1", template.AuthorUserId);
        Assert.Null(template.ApproverUserId);
        Assert.Null(template.ApprovedAtUtc);
    }

    [Fact]
    public void A_name_outside_the_catalogue_is_refused()
    {
        var failure = Assert.Throws<GraphSpecNameRefusedException>(() => GraphSpecTemplate.Create(
            "tenant-1",
            "a-graph-of-nobody",
            "graph: intake",
            "author-1",
            Now));

        Assert.Equal("a-graph-of-nobody", failure.Name);
    }

    [Fact]
    public void A_template_without_a_definition_is_refused()
    {
        Assert.Throws<GraphSpecDefinitionRefusedException>(() => GraphSpecTemplate.Create(
            "tenant-1",
            GraphSpecCatalogue.TheIntakeTemplate,
            "  ",
            "author-1",
            Now));
    }

    [Fact]
    public void A_definition_that_is_bigger_than_the_payload_of_a_run_is_refused()
    {
        var definition = new string('x', GraphSpecPolicy.DefinitionMaxBytes + 1);

        Assert.Throws<GraphSpecDefinitionRefusedException>(() => GraphSpecTemplate.Create(
            "tenant-1",
            GraphSpecCatalogue.TheIntakeTemplate,
            definition,
            "author-1",
            Now));
    }

    [Fact]
    public void A_change_creates_the_next_version_and_sends_it_to_the_review()
    {
        var template = Given();

        template.Change(null, "graph: intake, with the classification", "author-2", Now);

        Assert.Equal(2, template.Version);
        Assert.Equal(GraphSpecTemplateStatus.InReview, template.Status);
        Assert.Equal("author-2", template.AuthorUserId);
    }

    [Fact]
    public void A_change_that_names_another_graph_of_the_catalogue_is_refused()
    {
        var template = Given();

        Assert.Throws<GraphSpecNameRefusedException>(
            () => template.Change("a-graph-of-nobody", null, "author-2", Now));
    }

    [Fact]
    public void The_author_of_a_version_may_not_approve_it()
    {
        var template = Given();

        Assert.Throws<GraphSpecFourEyesException>(() => template.Approve("author-1", Now));

        Assert.Equal(GraphSpecTemplateStatus.InReview, template.Status);
    }

    [Fact]
    public void Another_officer_approves_the_version()
    {
        var template = Given();

        template.Approve("approver-1", Now);

        Assert.Equal(GraphSpecTemplateStatus.Approved, template.Status);
        Assert.Equal("approver-1", template.ApproverUserId);
        Assert.Equal(Now, template.ApprovedAtUtc);
    }

    [Fact]
    public void A_version_that_was_decided_is_not_decided_again()
    {
        var template = Given();

        template.Approve("approver-1", Now);

        Assert.Throws<GraphSpecNotInReviewException>(() => template.Approve("approver-2", Now));
    }

    [Fact]
    public void A_refusal_carries_its_reason()
    {
        var template = Given();

        var failure = Assert.Throws<GraphSpecRefusalReasonRefusedException>(
            () => template.Refuse("approver-1", "  ", Now));

        Assert.NotNull(failure);
        Assert.Equal(GraphSpecTemplateStatus.InReview, template.Status);
    }

    [Fact]
    public void A_refused_version_is_not_under_review_any_more()
    {
        var template = Given();

        template.Refuse("approver-1", "the graph is not the one of the plan", Now);

        Assert.Equal(GraphSpecTemplateStatus.Refused, template.Status);
        Assert.Equal("the graph is not the one of the plan", template.RefusalReason);

        // The next version is a change.
        template.Change(null, "graph: intake, the second one", "author-2", Now);

        Assert.Equal(2, template.Version);
        Assert.Equal(GraphSpecTemplateStatus.InReview, template.Status);
        Assert.Null(template.RefusalReason);
    }

    [Fact]
    public void The_precondition_of_a_change_is_optional()
    {
        var template = Given();

        template.EnsureContentIs(null);

        Assert.Throws<GraphSpecContentChangedException>(() => template.EnsureContentIs("a-stale-hash"));
    }

    [Fact]
    public void The_content_the_caller_read_is_the_content_that_is_written()
    {
        var template = Given();

        template.EnsureContentIs(template.ContentSha256);
    }

    [Fact]
    public void The_hash_moves_with_the_content()
    {
        var template = Given();
        var before = template.ContentSha256;

        template.Change(null, "graph: intake, with the classification", "author-2", Now);

        Assert.NotEqual(before, template.ContentSha256);
    }

    [Fact]
    public void The_state_of_a_template_is_read_out_of_the_wire()
    {
        Assert.True(GraphSpecTemplateStatuses.TryParse("in_review", out var status));
        Assert.Equal(GraphSpecTemplateStatus.InReview, status);

        Assert.True(GraphSpecTemplateStatuses.TryParse("approved", out var approved));
        Assert.Equal(GraphSpecTemplateStatus.Approved, approved);

        // A state that nobody knows is no state.
        Assert.False(GraphSpecTemplateStatuses.TryParse("published", out var unknown));
        Assert.Equal(GraphSpecTemplateStatus.Unknown, unknown);
    }

    [Fact]
    public void The_version_of_the_template_is_the_history_of_its_approvals()
    {
        var template = Given();

        template.Approve("approver-1", Now);

        var version = template.TheVersion();

        Assert.Equal(1, version.VersionNumber);
        Assert.Equal(GraphSpecTemplateStatus.Approved, version.Status);
        Assert.Equal("approver-1", version.ApproverUserId);
        Assert.Equal(Now, version.ApprovedAtUtc);
    }

    private static GraphSpecTemplate Given() =>
        GraphSpecTemplate.Create(
            "tenant-1",
            GraphSpecCatalogue.TheIntakeTemplate,
            "graph: intake",
            "author-1",
            Now);
}
