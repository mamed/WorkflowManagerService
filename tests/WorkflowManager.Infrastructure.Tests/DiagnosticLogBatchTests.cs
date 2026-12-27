using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The removal of the logs that are too old to keep is done in batches, and the token
/// of the caller governs the rounds of the removal.
/// </summary>
/// <remarks>
/// The loop of the rounds is proved apart from the database: the round that was
/// cancelled is one statement, and a statement that is cancelled removes nothing - so
/// a removal that stops leaves no half-removed batch behind.
/// </remarks>
public class DiagnosticLogBatchTests
{
    [Fact]
    public async Task The_removal_stops_between_two_rounds_when_the_token_is_cancelled()
    {
        using var cancelled = new CancellationTokenSource();

        var rounds = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PostgresDiagnosticLogStore.RemoveInBatchesAsync(
                _ =>
                {
                    rounds++;

                    // The token is cancelled while the first round runs: the round that
                    // follows it is never started.
                    cancelled.Cancel();

                    return Task.FromResult(PostgresDiagnosticLogStore.DefaultBatchSize);
                },
                cancelled.Token));

        // The token is read before every round, so the removal stops between two rounds.
        Assert.Equal(1, rounds);
    }

    [Fact]
    public async Task The_removal_ends_when_a_round_removes_less_than_a_batch()
    {
        var rounds = 0;

        var removed = await PostgresDiagnosticLogStore.RemoveInBatchesAsync(
            _ => Task.FromResult(rounds++ == 0 ? PostgresDiagnosticLogStore.DefaultBatchSize : 3),
            CancellationToken.None);

        // The first round filled a whole batch, so a second round was needed; the second
        // one did not, so the removal ended.
        Assert.Equal(2, rounds);
        Assert.Equal(PostgresDiagnosticLogStore.DefaultBatchSize + 3, removed);
    }
}
