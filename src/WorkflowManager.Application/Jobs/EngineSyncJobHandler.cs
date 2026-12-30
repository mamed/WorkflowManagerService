using Microsoft.Extensions.Logging;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The job that drives the engine again for the workflows whose drive is still open.
/// </summary>
/// <remarks>
/// The platform commits its decision first and drives the engine afterwards. A drive that
/// failed leaves the platform committed and the engine behind: the workflow of the engine
/// waits for a step of the platform that is not coming, and it would wait for ever.
///
/// This job is what closes that gap: it finds the workflows that carry an open drive,
/// tells a drive that never happened from a drive whose outcome was never written, and
/// drives the engine again or writes the outcome it reads.
///
/// Every workflow is repaired on its own: a workflow that cannot be repaired does not stop
/// the workflows behind it, and the round reports the failures at the end.
///
/// Every workflow of the batch is repaired in a scope of its own: the write of a workflow
/// that fails leaves the state of the store behind it, and the workflows behind it are
/// written all the same.
///
/// A drive that was asked for a moment ago is left alone: the request that asked for it
/// may still be working on it - the engine is driven after the commit of the decision -
/// and a job that drives the engine again in the middle of that drive runs the step
/// twice and takes the row of the workflow away from the request that owns it. The
/// request would lose the race and answer with a conflict, although its decision was
/// committed. A drive that is old enough is repaired: the request that asked for it is
/// gone by then.
/// </remarks>
public sealed class EngineSyncJobHandler(
    IWorkflowRepository repository,
    IJobItemScopeFactory itemScopes,
    IDispatcherLease lease,
    IClock clock,
    ILogger<EngineSyncJobHandler> logger)
    : IPlatformInternalJobHandler
{
    /// <summary>How many workflows one round looks at.</summary>
    public const int DefaultBatchSize = 100;

    /// <summary>
    /// The key of the lease of the single active dispatcher of the engine.
    /// </summary>
    /// <remarks>
    /// The engine is dispatched by one worker at a time. The lease is taken on this key,
    /// so the workers that run the round of the platform contend for one dispatch and not
    /// for a dispatch of their own.
    /// </remarks>
    public const string DispatchLeaseKey = "engine-dispatch";

    /// <summary>
    /// How long the dispatcher holds the lease before it expires.
    /// </summary>
    /// <remarks>
    /// The holder renews the lease with a heartbeat while the round dispatches, so the
    /// lease outlives a round that takes its time. A worker that dies stops heartbeating,
    /// and the lease expires after this long - another worker takes it and the dispatch is
    /// not lost with the worker that died.
    /// </remarks>
    public static readonly TimeSpan DispatchLeaseDuration = TimeSpan.FromSeconds(30);

    /// <summary>How many workflows one round looks at at most.</summary>
    public const int MaxBatchSize = 500;

    /// <summary>
    /// How long a drive has to be open before the job repairs it, in seconds.
    /// </summary>
    /// <remarks>
    /// The window is wide enough for the drive of a request that is working on it - the
    /// engine is driven after the commit of the decision, and the drive of the engine
    /// takes its time - and for the clocks of two hosts that do not run at exactly the
    /// same speed.
    /// </remarks>
    public const int DefaultMinimumDriveAgeSeconds = 120;

    public string JobName => WorkflowJobNames.EngineSync;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        // The single active dispatcher: the engine is dispatched by one worker at a time.
        // The round takes the lease of the dispatch; a round that finds the lease held by
        // another worker leaves the dispatch to it and does not dispatch beside it.
        var holder = $"engine-sync-{Guid.NewGuid():N}";

        var acquired = await lease.TryAcquireAsync(
            DispatchLeaseKey,
            holder,
            DispatchLeaseDuration,
            clock.UtcNow,
            cancellationToken);

        if (!acquired)
        {
            logger.LogInformation(
                "The engine dispatch is held by another worker; this round is left to it.");

            return;
        }

        try
        {
            await DispatchAsync(payload, holder, cancellationToken);
        }
        finally
        {
            // The lease is released when the round is done, so the next round - on this
            // worker or on another one - takes it at once and does not wait for the expiry.
            await lease.ReleaseAsync(DispatchLeaseKey, holder, cancellationToken);
        }
    }

    /// <summary>
    /// The round itself: it drives the engine again for the workflows whose drive is open.
    /// </summary>
    /// <remarks>
    /// The lease is renewed with a heartbeat while the round works, so a round that takes
    /// its time does not lose the lease to another worker.
    /// </remarks>
    private async Task DispatchAsync(
        IReadOnlyDictionary<string, string?> payload,
        string holder,
        CancellationToken cancellationToken)
    {
        var minimumAge = ReadMinimumDriveAge(payload);

        var pending = await repository.ListWithPendingDriveAsync(
            ReadBatchSize(payload),
            cancellationToken);

        var failures = new List<Exception>();

        foreach (var instance in pending)
        {
            var drive = instance.PendingDrive;

            if (drive is null)
            {
                continue;
            }

            if (IsStillInFlight(drive, minimumAge))
            {
                // The request that asked for the drive is probably still working on it:
                // the drive is left alone, and a later round repairs it if the request
                // never came back.
                logger.LogInformation(
                    "The drive of the instance {InstanceId} was asked for at {RequestedAtUtc} and is left to the request that asked for it.",
                    instance.Id,
                    drive.RequestedAtUtc);

                continue;
            }

            try
            {
                await RepairAsync(instance, drive, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                failures.Add(failure);
            }

            // The heartbeat: the lease is renewed while the round dispatches.
            await lease.RenewAsync(
                DispatchLeaseKey,
                holder,
                DispatchLeaseDuration,
                clock.UtcNow,
                cancellationToken);
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"{failures.Count} of the {pending.Count} workflows could not be repaired.",
                failures);
        }
    }

    /// <summary>
    /// Repairs one workflow.
    /// </summary>
    /// <remarks>
    /// The repair happens in a scope of its own: a scope carries the state of the store,
    /// so a workflow whose write fails would leave that state behind it and every
    /// workflow behind it would fail with it.
    /// </remarks>
    private async Task RepairAsync(
        WorkflowInstance instance,
        PendingEngineDrive drive,
        CancellationToken cancellationToken)
    {
        await using var item = itemScopes.Create();

        var drives = item.Resolve<EngineDriveCoordinator>();

        var repaired = await drives.RepairAsync(instance, drive, cancellationToken);

        if (!repaired)
        {
            // The drive is still open: the round comes back for it.
            logger.LogWarning(
                "The engine did not run the {Action} of the instance {InstanceId}; the drive stays open.",
                drive.Action,
                instance.Id);
        }
    }

    private static int ReadBatchSize(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue("batchSize", out var value)
            && int.TryParse(value, out var batchSize)
            && batchSize > 0)
        {
            return Math.Min(batchSize, MaxBatchSize);
        }

        return DefaultBatchSize;
    }

    /// <summary>
    /// How long a drive has to be open before the job repairs it.
    /// </summary>
    private static TimeSpan ReadMinimumDriveAge(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue("minimumDriveAgeSeconds", out var value)
            && int.TryParse(value, out var seconds)
            && seconds >= 0)
        {
            return TimeSpan.FromSeconds(seconds);
        }

        return TimeSpan.FromSeconds(DefaultMinimumDriveAgeSeconds);
    }

    /// <summary>
    /// Whether the request that asked for the drive may still be working on it.
    /// </summary>
    /// <remarks>
    /// The drive carries the moment the platform asked for it, so the job compares two
    /// moments of the same clock - the clock of the platform. A drive that was asked for
    /// a moment ago belongs to a request that is probably still driving the engine.
    /// </remarks>
    private bool IsStillInFlight(PendingEngineDrive drive, TimeSpan minimumAge) =>
        clock.UtcNow - drive.RequestedAtUtc < minimumAge;
}
