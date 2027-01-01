using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Core.Tests;

public class AuditEventTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Created_event_carries_the_full_context()
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal) { ["field"] = "status" };

        var auditEvent = AuditEvent.Create(
            tenantId: "tenant-1",
            correlationId: "corr-1",
            action: "Workflow.Approval.Decide",
            resourceType: "ApprovalTask",
            resourceId: "task-1",
            outcome: AuditOutcome.Succeeded,
            timestampUtc: Now,
            actorUserId: "user-1",
            metadata: metadata);

        Assert.NotEqual(Guid.Empty, auditEvent.EventId);
        Assert.Equal("tenant-1", auditEvent.TenantId);
        Assert.Equal("corr-1", auditEvent.CorrelationId);
        Assert.Equal("user-1", auditEvent.ActorUserId);
        Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
        Assert.Equal(Now, auditEvent.TimestampUtc);
        Assert.Equal("status", auditEvent.Metadata["field"]);
    }

    [Fact]
    public void Metadata_is_never_null()
    {
        var auditEvent = AuditEvent.Create(
            "tenant-1",
            "corr-1",
            "Workflow.Instance.Start",
            "WorkflowInstance",
            "instance-1",
            AuditOutcome.Succeeded,
            Now);

        Assert.NotNull(auditEvent.Metadata);
        Assert.Empty(auditEvent.Metadata);
    }

    [Fact]
    public void A_request_that_names_no_resource_of_its_own_still_leaves_a_record()
    {
        // A request that touches no resource of its own names no resource: the record
        // says so with the placeholder, and it exists. A record that refused to exist
        // would hide the request it is meant to explain - the behaviour of the trail
        // catches the failure of the write and lets the answer of the request stand, so
        // the request succeeds and the trail says nothing about it.
        var auditEvent = AuditEvent.Create(
            "tenant-1",
            "corr-1",
            "ai.runs_listed",
            "AiRun",
            string.Empty,
            AuditOutcome.Succeeded,
            Now);

        Assert.Equal(AuditEvent.NoResourceOfItsOwn, auditEvent.ResourceId);
    }

    [Fact]
    public void A_restored_record_carries_the_id_it_was_written_with()
    {
        var eventId = Guid.NewGuid();

        var auditEvent = AuditEvent.Restore(
            eventId,
            "tenant-1",
            "corr-1",
            "Workflow.Instance.Start",
            "WorkflowInstance",
            "instance-1",
            AuditOutcome.Succeeded,
            Now,
            "user-1");

        Assert.Equal(eventId, auditEvent.EventId);
        Assert.Equal("user-1", auditEvent.ActorUserId);
        Assert.Equal("instance-1", auditEvent.ResourceId);
    }
}
