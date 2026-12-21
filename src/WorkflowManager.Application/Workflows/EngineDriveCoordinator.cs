using Microsoft.Extensions.Logging;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Commits the decision of the platform first and drives the engine afterwards.
/// </summary>
/// <remarks>
/// The engine keeps its own tables and writes them with its own transaction. A drive
/// inside the transaction of the platform could leave the two apart: a commit that was
/// refused after the engine ran left the engine's workflow over while the platform still
/// waited for a decision that was never written, and a later approval drove an engine
/// whose workflow was over.
///
/// The order is therefore: the platform writes its decision and commits it, the engine is
/// driven afterwards, and the outcome of the engine is written and committed on its own.
/// A drive that fails leaves the platform committed - the decision is a fact - and the
/// drive stays open: the job that drives the engine again finds it and drives it.
///
/// The drive is written with the decision, so a job finds it even when the request that
/// asked for it is gone. It carries the state the engine was in before the drive: the job
/// tells a drive that never happened from a drive whose outcome was never written by
/// comparing the state of the engine with the state it had before.
/// </remarks>
public sealed class EngineDriveCoordinator(
    IWorkflowRepository repository,
    IWorkflowEngineAdapter engine,
    EngineOutcomeReconciler reconciler,
    IUnitOfWork unitOfWork,
    ILogger<EngineDriveCoordinator> logger)
{
    /// <summary>
    /// Writes the drive, commits the decision of the platform and drives the engine.
    /// </summary>
    /// <remarks>
    /// The request does not fail when the drive fails: the decision of the platform is
    /// committed, and the drive stays open for the job. The caller learns the state the
    /// platform committed, and the workflow of the engine catches up.
    /// </remarks>
    /// <returns>Whether the engine did what the platform asked for.</returns>
    public Task<bool> DriveAsync(
        WorkflowInstance instance,
        PendingEngineDrive drive,
        CancellationToken cancellationToken) =>
        DriveCoreAsync(instance, drive, isRepair: false, cancellationToken);

    private async Task<bool> DriveCoreAsync(
        WorkflowInstance instance,
        PendingEngineDrive drive,
        bool isRepair,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(drive);

        // The state of the engine before the drive: the job needs it to tell a drive that
        // never happened from a drive whose outcome was never written.
        var state = await engine.GetStateAsync(instance, cancellationToken);

        var pending = drive.WithEngineState(state?.UpdatedAtUtc);

        if (isRepair)
        {
            instance.RefreshPendingDrive(pending);
        }
        else
        {
            instance.RecordPendingDrive(pending);
        }

        // The row is written before the engine is driven: a request that lost the race
        // against another one is refused here, and it never drives a workflow that another
        // request has already moved on.
        await repository.SaveInstanceAsync(instance, cancellationToken);
        await unitOfWork.FlushAsync(cancellationToken);

        // The decision of the platform is a fact before the engine is driven: the engine
        // writes its own tables with its own transaction, and a commit that was refused
        // after the engine ran left the two apart.
        await unitOfWork.CommitAsync(cancellationToken);

        EngineOutcome outcome;
        bool driven;

        try
        {
            (outcome, driven) = await DriveEngineAsync(instance, pending, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // The engine did not do what the platform asked for. The platform stays
            // committed - the decision is a fact - and the drive stays open: the job of
            // the platform drives the engine again.
            logger.LogWarning(
                failure,
                "The engine did not run the {Action} of the instance {InstanceId}; the drive stays open.",
                pending.Action,
                instance.Id);

            return false;
        }

        if (!driven)
        {
            // The workflow of the engine could not be stopped. The platform keeps the
            // state it decided on, and the drive stays open: the job of the platform stops
            // the workflow again. A workflow of the engine that waits for the steps of the
            // platform would wait for ever.
            logger.LogWarning(
                "The workflow of the engine of the instance {InstanceId} could not be stopped; the drive stays open.",
                instance.Id);

            return false;
        }

        // The engine did what the platform asked for: the drive is not open any more.
        instance.ClearPendingDrive();

        if (pending.Action == EngineDriveAction.Stop)
        {
            // The workflow of the engine was stopped: the platform keeps the state it
            // decided on, and the write of that state goes out with the commit.
            await repository.SaveInstanceAsync(instance, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);

            return true;
        }

        // The engine decides whether the workflow runs on or ends; the platform follows it.
        await reconciler.ApplyAsync(instance, outcome, cancellationToken);

        await unitOfWork.CommitAsync(cancellationToken);

        return true;
    }

    /// <summary>
    /// Drives the engine again for a workflow whose drive is still open.
    /// </summary>
    /// <remarks>
    /// A drive that is still open is one of two things: the engine never did what the
    /// platform asked for, or it did it and the outcome was never written. The state of
    /// the engine tells the two apart - it carries the moment the engine's workflow was
    /// last written before the drive was asked for, and a workflow that was written since
    /// then is a drive that happened.
    ///
    /// A drive that happened is not driven again - the engine would run the step twice -
    /// and the outcome of the engine is written instead. A drive that never happened is
    /// driven again. An engine that has no workflow for the instance has nothing to
    /// drive: the drive is closed and the platform keeps the state it decided on.
    /// </remarks>
    /// <returns>Whether the drive is not open any more.</returns>
    public async Task<bool> RepairAsync(
        WorkflowInstance instance,
        PendingEngineDrive drive,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(drive);

        var state = await engine.GetStateAsync(instance, cancellationToken);

        if (state is null)
        {
            // The engine has no workflow for the instance: there is nothing to drive, and
            // the platform keeps the state it decided on.
            instance.ClearPendingDrive();

            await repository.SaveInstanceAsync(instance, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);

            return true;
        }

        if (drive.EngineUpdatedAtUtc is { } baseline
            && state.UpdatedAtUtc is { } written
            && written != baseline)
        {
            // The engine's workflow was written since the drive was asked for: the drive
            // happened and its outcome was never written. The engine is not driven again -
            // it would run the step twice - and the platform follows the engine.
            instance.ClearPendingDrive();

            await reconciler.ApplyAsync(instance, new EngineOutcome(state.Status), cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);

            return true;
        }

        // The engine did not do what the platform asked for: it is driven again.
        return await DriveCoreAsync(instance, drive, isRepair: true, cancellationToken);
    }

    /// <summary>
    /// Drives the engine and reports what it did with the workflow.
    /// </summary>
    /// <remarks>
    /// The second part of the answer says whether the drive happened: the workflow of the
    /// engine could not be stopped, and a drive that did not happen leaves the drive open.
    /// </remarks>
    private async Task<(EngineOutcome Outcome, bool Driven)> DriveEngineAsync(
        WorkflowInstance instance,
        PendingEngineDrive drive,
        CancellationToken cancellationToken) =>
        drive.Action switch
        {
            EngineDriveAction.Advance => (
                await engine.AdvanceAsync(
                    instance,
                    drive.StepKey ?? throw new InvalidOperationException("The drive of a step needs a step."),
                    drive.Context,
                    cancellationToken),
                true),

            EngineDriveAction.Resume => (
                await engine.ResumeAsync(
                    instance,
                    drive.Signal ?? string.Empty,
                    cancellationToken),
                true),

            // The platform decides its own endings: the engine's workflow is over, and the
            // platform keeps the state it decided on.
            EngineDriveAction.Stop => (
                EngineOutcome.Unknown,
                await engine.CancelAsync(instance, drive.Reason, cancellationToken)),

            _ => throw new InvalidOperationException($"The drive {drive.Action} is not known."),
        };
}
