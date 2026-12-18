using WorkflowManager.Application.Behaviors;
using WorkflowManager.Application.Requests;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The compensation of a request undoes the work the request did outside the transaction
/// of the platform. It lives in the scope of the request, and a scope may serve more than
/// one request - so the compensation of a committed request must not run for a later
/// request that fails in the same scope.
/// </summary>
public class UnitOfWorkCompensationTests
{
    private sealed record SampleRequest : IRequest<string>;

    private static UnitOfWorkBehavior<SampleRequest, string> Behavior(
        RequestCompensation compensation,
        FakeUnitOfWork unitOfWork) =>
        new(unitOfWork, compensation);

    [Fact]
    public async Task A_committed_request_leaves_no_compensation_behind()
    {
        var compensation = new RequestCompensation();
        var undone = false;

        compensation.Add(_ =>
        {
            undone = true;
            return Task.CompletedTask;
        });

        var behavior = Behavior(compensation, new FakeUnitOfWork());

        var response = await behavior.HandleAsync(
            new SampleRequest(),
            _ => Task.FromResult("done"),
            CancellationToken.None);

        Assert.Equal("done", response);
        Assert.False(undone);
    }

    [Fact]
    public async Task A_failing_request_does_not_undo_the_work_of_a_committed_request()
    {
        // One scope, two requests: the first one commits, the second one fails.
        var compensation = new RequestCompensation();
        var unitOfWork = new FakeUnitOfWork();
        var undone = false;

        compensation.Add(_ =>
        {
            undone = true;
            return Task.CompletedTask;
        });

        var first = Behavior(compensation, unitOfWork);

        await first.HandleAsync(
            new SampleRequest(),
            _ => Task.FromResult("done"),
            CancellationToken.None);

        var second = Behavior(compensation, unitOfWork);

        await Assert.ThrowsAsync<InvalidOperationException>(() => second.HandleAsync(
            new SampleRequest(),
            _ => throw new InvalidOperationException("the request did not go through"),
            CancellationToken.None));

        // The work of the committed request is not undone by the failure of the second one.
        Assert.False(undone);
    }

    [Fact]
    public async Task The_compensations_run_in_the_opposite_order_of_the_work()
    {
        var compensation = new RequestCompensation();
        var order = new List<string>();

        compensation.Add(_ =>
        {
            order.Add("first");
            return Task.CompletedTask;
        });

        compensation.Add(_ =>
        {
            order.Add("second");
            return Task.CompletedTask;
        });

        compensation.Add(_ =>
        {
            order.Add("third");
            return Task.CompletedTask;
        });

        await compensation.RunAsync();

        // The last thing that was done is the first thing that is undone.
        Assert.Equal(["third", "second", "first"], order);
    }

    [Fact]
    public async Task A_compensation_runs_only_once()
    {
        var compensation = new RequestCompensation();
        var runs = 0;

        compensation.Add(_ =>
        {
            runs++;
            return Task.CompletedTask;
        });

        await compensation.RunAsync();
        await compensation.RunAsync();

        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task A_compensation_that_fails_does_not_hide_the_failure_of_the_request()
    {
        var compensation = new RequestCompensation();

        compensation.Add(_ => throw new InvalidOperationException("the cleanup failed"));

        var failure = await Assert.ThrowsAsync<AggregateException>(() => compensation.RunAsync());

        Assert.Single(failure.InnerExceptions);
        Assert.Equal("the cleanup failed", failure.InnerExceptions[0].Message);
    }
}
