using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The catalogue of the jobs is checked before the host serves a request: two handlers
/// that claim the same name would leave the one of the platform to chance.
/// </summary>
public class JobCatalogValidatorTests
{
    [Fact]
    public void Two_handlers_that_claim_the_same_name_are_a_conflict()
    {
        var conflicts = JobCatalogValidator.FindConflicts(
            [new FakeUpperSystemJobHandler(), new FakeUpperSystemJobHandler()]);

        var conflict = Assert.Single(conflicts);

        Assert.Contains(FakeUpperSystemJobHandler.Name, conflict, StringComparison.Ordinal);
    }

    [Fact]
    public void Handlers_with_names_of_their_own_are_no_conflict()
    {
        var conflicts = JobCatalogValidator.FindConflicts(
            [new FakeUpperSystemJobHandler(), new AnotherUpperSystemJobHandler()]);

        Assert.Empty(conflicts);
    }

    /// <summary>A second job of an upper system, with a name of its own.</summary>
    private sealed class AnotherUpperSystemJobHandler : IWorkflowJobHandler
    {
        public string JobName => "another.upper.job";

        public Task ExecuteAsync(
            IReadOnlyDictionary<string, string?> payload,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
