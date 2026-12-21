using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The drive of the engine that the platform asked for and that is still open.
/// </summary>
public class PendingEngineDriveTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static WorkflowInstance RunningInstance() =>
        WorkflowInstance.Restore(
            id: Guid.NewGuid(),
            definitionId: Guid.NewGuid(),
            definitionVersion: 1,
            correlationId: "corr-1",
            externalEntityType: "Task",
            externalEntityId: "1042",
            currentStepKey: "review",
            status: WorkflowStatus.Running,
            initiatedByUserId: "user-1",
            tenantId: "tenant-1",
            createdAtUtc: Now,
            completedAtUtc: null,
            failureReason: null,
            engineInstanceId: "engine-1");

    [Fact]
    public void A_new_instance_has_no_open_drive()
    {
        Assert.Null(RunningInstance().PendingDrive);
    }

    [Fact]
    public void The_drive_of_the_platform_is_kept_on_the_workflow()
    {
        var instance = RunningInstance();

        instance.RecordPendingDrive(PendingEngineDrive.Resume("approved", Now));

        var drive = Assert.IsType<PendingEngineDrive>(instance.PendingDrive);
        Assert.Equal(EngineDriveAction.Resume, drive.Action);
        Assert.Equal("approved", drive.Signal);
        Assert.Equal(Now, drive.RequestedAtUtc);
    }

    [Fact]
    public void The_drive_of_the_platform_carries_the_state_of_the_engine()
    {
        var instance = RunningInstance();
        var engineState = Now.AddMinutes(-5);

        instance.RecordPendingDrive(
            PendingEngineDrive.AdvanceTo("review", new Dictionary<string, string?>(), Now)
                .WithEngineState(engineState));

        Assert.Equal(engineState, instance.PendingDrive!.EngineUpdatedAtUtc);
        Assert.Equal("review", instance.PendingDrive.StepKey);
    }

    [Fact]
    public void The_engine_that_did_what_it_was_asked_for_leaves_no_drive_behind()
    {
        var instance = RunningInstance();
        instance.RecordPendingDrive(PendingEngineDrive.Stop("the gate was rejected", Now));

        instance.ClearPendingDrive();

        Assert.Null(instance.PendingDrive);
    }

    [Fact]
    public void A_restored_workflow_carries_its_open_drive()
    {
        var drive = PendingEngineDrive.AdvanceTo("review", new Dictionary<string, string?>(), Now);

        var instance = WorkflowInstance.Restore(
            id: Guid.NewGuid(),
            definitionId: Guid.NewGuid(),
            definitionVersion: 1,
            correlationId: "corr-1",
            externalEntityType: "Task",
            externalEntityId: "1042",
            currentStepKey: "review",
            status: WorkflowStatus.Running,
            initiatedByUserId: "user-1",
            tenantId: "tenant-1",
            createdAtUtc: Now,
            completedAtUtc: null,
            failureReason: null,
            engineInstanceId: "engine-1",
            pendingDrive: drive);

        Assert.Equal(drive, instance.PendingDrive);
    }

    [Fact]
    public void A_conflicting_drive_cannot_silently_overwrite_an_open_drive()
    {
        var instance = RunningInstance();
        instance.RecordPendingDrive(PendingEngineDrive.Resume("approved", Now));

        Assert.Throws<WorkflowTransitionException>(() =>
            instance.RecordPendingDrive(PendingEngineDrive.AdvanceTo("next", new Dictionary<string, string?>(), Now)));
    }

    [Fact]
    public void A_stop_drive_may_supersede_an_open_drive()
    {
        var instance = RunningInstance();
        instance.RecordPendingDrive(PendingEngineDrive.Resume("approved", Now));

        instance.RecordPendingDrive(PendingEngineDrive.Stop("cancelled", Now.AddSeconds(5)));

        Assert.Equal(EngineDriveAction.Stop, instance.PendingDrive!.Action);
    }

    [Fact]
    public void Refreshing_an_open_drive_replaces_it_for_retry()
    {
        var instance = RunningInstance();
        var original = PendingEngineDrive.Resume("approved", Now);
        instance.RecordPendingDrive(original);

        var refreshed = original.WithEngineState(Now.AddMinutes(-1));
        instance.RefreshPendingDrive(refreshed);

        Assert.Equal(refreshed, instance.PendingDrive);
    }
}
