using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The removal of the logs that are too old to keep is done in batches, and the token
/// of the caller governs the rounds of the removal.
/// </summary>
/// <remarks>
/// The loop of the rounds is proved apart from the database: the token is read before
/// every round, so a removal that is cancelled stops between two rounds. The round
/// itself is one statement, and a statement either commits or does not - that is the
/// store's own claim, and the loop does not change it.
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
                PostgresDiagnosticLogStore.DefaultBatchSize,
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
            PostgresDiagnosticLogStore.DefaultBatchSize,
            CancellationToken.None);

        // The first round filled a whole batch, so a second round was needed; the second
        // one did not, so the removal ended.
        Assert.Equal(2, rounds);
        Assert.Equal(PostgresDiagnosticLogStore.DefaultBatchSize + 3, removed);
    }

    [Fact]
    public async Task The_removal_ends_when_a_round_removes_less_than_the_batch_it_was_given()
    {
        var rounds = 0;

        var removed = await PostgresDiagnosticLogStore.RemoveInBatchesAsync(
            _ => Task.FromResult(rounds++ == 0 ? 10 : 9),
            10,
            CancellationToken.None);

        // The batch is the one the caller gave and not the default of the store: a round
        // that removed a whole batch of it needs another round, and a round that removed
        // less than it ends the removal.
        Assert.Equal(2, rounds);
        Assert.Equal(19, removed);
    }
}
