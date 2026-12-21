using Microsoft.Extensions.Logging.Abstractions;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The job that removes the diagnostic logs that are too old to keep.
/// </summary>
public class LogRetentionJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_logs_that_are_too_old_to_keep_are_removed()
    {
        var store = new FakeDiagnosticLogStore();

        var handler = new LogRetentionJobHandler(
            store,
            new FakeClock(Now),
            NullLogger<LogRetentionJobHandler>.Instance);

        await handler.ExecuteAsync(
            new Dictionary<string, string?> { ["retentionDays"] = "30" },
            CancellationToken.None);

        Assert.Equal(Now.AddDays(-30).UtcDateTime, store.Cutoff);
        Assert.Equal(1, store.Calls);
    }

    [Fact]
    public async Task A_deployment_that_says_nothing_keeps_the_logs_for_a_fortnight()
    {
        var store = new FakeDiagnosticLogStore();

        var handler = new LogRetentionJobHandler(
            store,
            new FakeClock(Now),
            NullLogger<LogRetentionJobHandler>.Instance);

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None);

        Assert.Equal(Now.AddDays(-LogRetentionJobHandler.DefaultRetentionDays).UtcDateTime, store.Cutoff);
    }

    [Fact]
    public async Task A_window_of_less_than_a_day_is_raised_to_a_day()
    {
        var store = new FakeDiagnosticLogStore();

        var handler = new LogRetentionJobHandler(
            store,
            new FakeClock(Now),
            NullLogger<LogRetentionJobHandler>.Instance);

        await handler.ExecuteAsync(
            new Dictionary<string, string?> { ["retentionDays"] = "0" },
            CancellationToken.None);

        Assert.Equal(Now.AddDays(-LogRetentionJobHandler.MinimumRetentionDays).UtcDateTime, store.Cutoff);
    }

    [Fact]
    public async Task A_window_that_is_not_a_number_is_the_window_of_the_platform()
    {
        var store = new FakeDiagnosticLogStore();

        var handler = new LogRetentionJobHandler(
            store,
            new FakeClock(Now),
            NullLogger<LogRetentionJobHandler>.Instance);

        await handler.ExecuteAsync(
            new Dictionary<string, string?> { ["retentionDays"] = "a fortnight" },
            CancellationToken.None);

        Assert.Equal(Now.AddDays(-LogRetentionJobHandler.DefaultRetentionDays).UtcDateTime, store.Cutoff);
    }

    [Fact]
    public async Task A_failure_of_the_store_is_not_swallowed()
    {
        var store = new FakeDiagnosticLogStore { Failure = new InvalidOperationException("the table is not there") };

        var handler = new LogRetentionJobHandler(
            store,
            new FakeClock(Now),
            NullLogger<LogRetentionJobHandler>.Instance);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None));

        Assert.Equal("the table is not there", failure.Message);
    }

    [Fact]
    public async Task A_window_above_the_maximum_is_clamped()
    {
        var store = new FakeDiagnosticLogStore();

        var handler = new LogRetentionJobHandler(
            store,
            new FakeClock(Now),
            NullLogger<LogRetentionJobHandler>.Instance);

        await handler.ExecuteAsync(
            new Dictionary<string, string?> { ["retentionDays"] = "999999999" },
            CancellationToken.None);

        Assert.Equal(Now.AddDays(-LogRetentionJobHandler.MaxRetentionDays).UtcDateTime, store.Cutoff);
    }

    /// <summary>
    /// The store of the logs, with the cutoff it was asked for.
    /// </summary>
    private sealed class FakeDiagnosticLogStore : IDiagnosticLogStore
    {
        public DateTime Cutoff { get; private set; }

        public int Calls { get; private set; }

        public Exception? Failure { get; init; }

        public Task<int> RemoveOlderThanAsync(DateTime cutoffUtc, CancellationToken cancellationToken)
        {
            Calls++;
            Cutoff = cutoffUtc;

            if (Failure is not null)
            {
                throw Failure;
            }

            return Task.FromResult(0);
        }
    }
}
