using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Service.Api.Publishing;

/// <summary>
/// How the outbox is dispatched.
/// </summary>
/// <param name="BatchSize">How many messages one round carries out.</param>
/// <param name="Interval">How long the host waits between two rounds.</param>
public sealed record OutboxDispatchOptions(int BatchSize, TimeSpan Interval);

/// <summary>
/// Carries the outbox messages out to the clients.
/// </summary>
/// <remarks>
/// The messages are written in the transaction of the request that raised the events, so
/// nothing is lost when a request is rolled back. Something has to carry them out,
/// though: without this the events of the platform stay in the table and the clients
/// never hear about them.
/// </remarks>
public sealed class OutboxDispatchWorker(
    IServiceScopeFactory scopeFactory,
    OutboxDispatchOptions options,
    ILogger<OutboxDispatchWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception failure)
            {
                // A round that fails is not the end of the world: the messages stay
                // pending and the next round tries again.
                logger.LogError(failure, "The outbox could not be dispatched.");
            }

            try
            {
                await Task.Delay(options.Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// One round: the pending messages are published.
    /// </summary>
    public async Task<int> DispatchOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();

        return await dispatcher.DispatchPendingAsync(options.BatchSize, cancellationToken);
    }
}
