using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The envelope of the frozen baseline (§2.1): the activities a definition may carry,
/// and the expressions they may carry with them.
/// </summary>
public class WorkflowSafetyPolicyTests
{
    [Fact]
    public void The_catalogue_holds_the_activities_the_baseline_names()
    {
        Assert.Equal(
            new[]
            {
                "FlowDecision",
                "FlowSwitch",
                "SetVariable",
                "Timer",
                "CmsApproval",
                "CmsTask",
                "CmsOutboxNotification",
            },
            WorkflowActivityCatalogue.Allowed);
    }

    [Theory]
    [InlineData("HttpRequest")]
    [InlineData("Script")]
    [InlineData("RunJavaScript")]
    [InlineData("ResolveService")]
    [InlineData("SubWorkflow")]
    public void An_activity_the_baseline_forbids_is_refused_by_name(string type)
    {
        var refusal = WorkflowSafetyPolicy.RefusalOf(
            [WorkflowActivity.Create(type, "the activity")]);

        Assert.NotNull(refusal);
        Assert.Contains(type, refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void An_activity_nobody_knows_is_refused_with_the_catalogue()
    {
        var refusal = WorkflowSafetyPolicy.RefusalOf(
            [WorkflowActivity.Create("DoWhatYouWant", "the activity")]);

        Assert.NotNull(refusal);
        Assert.Contains("DoWhatYouWant", refusal, StringComparison.Ordinal);
        Assert.Contains("FlowDecision", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_definition_of_the_catalogue_is_allowed()
    {
        var activities = new[]
        {
            WorkflowActivity.Create("FlowDecision", "the branch"),
            WorkflowActivity.Create("Timer", "the wait"),
            WorkflowActivity.Create("CmsApproval", "the approval"),
        };

        Assert.True(WorkflowSafetyPolicy.IsAllowed(activities));
    }

    [Fact]
    public void An_expression_that_calls_a_safe_function_is_allowed()
    {
        var activity = WorkflowActivity.Create("SetVariable", "the sum", "Sum(count, 2)");

        Assert.True(WorkflowSafetyPolicy.IsAllowed([activity]));
    }

    [Theory]
    [InlineData("ReadFile('a')")]
    [InlineData("Environment.Get()")]
    [InlineData("obj.GetType()")]
    [InlineData("new HttpClient()")]
    public void An_expression_that_reaches_outside_is_refused(string expression)
    {
        var refusal = WorkflowExpressionPolicy.RefusalOf(expression);

        Assert.NotNull(refusal);
    }

    [Fact]
    public void An_expression_that_calls_a_function_nobody_knows_is_refused()
    {
        var refusal = WorkflowExpressionPolicy.RefusalOf("Shell('ls')");

        Assert.NotNull(refusal);
        Assert.Contains("Shell", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_number_that_carries_a_point_is_not_a_path()
    {
        Assert.True(WorkflowExpressionPolicy.IsAllowed("Sum(count, 1.5)"));
    }
}
