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
/// </remarks>
public sealed class EngineSyncJobHandler(
    IWorkflowRepository repository,
    IJobItemScopeFactory itemScopes,
    ILogger<EngineSyncJobHandler> logger)
    : IPlatformInternalJobHandler
{
    /// <summary>How many workflows one round looks at.</summary>
    public const int DefaultBatchSize = 100;

    /// <summary>How many workflows one round looks at at most.</summary>
    public const int MaxBatchSize = 500;

    public string JobName => WorkflowJobNames.EngineSync;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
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

            try
            {
                await RepairAsync(instance, drive, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                failures.Add(failure);
            }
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
}
