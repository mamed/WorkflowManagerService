using System.Text.Json;
using WorkflowManager.Client.Contracts.Events;

namespace WorkflowManager.Client.Contracts.Tests;

/// <summary>
/// The events of the contract share one method and one shape, so the payload has to say
/// which event it carries.
/// </summary>
public class WorkflowEventReaderTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void The_alert_of_the_contract_is_read_out_of_its_payload()
    {
        var instanceId = Guid.NewGuid();

        var payload = JsonSerializer.SerializeToElement(
            new ExecutiveAlertRaisedEvent
            {
                EventType = nameof(ExecutiveAlertRaisedEvent),
                InstanceId = instanceId,
                Severity = "warning",
                Message = "The workflow waited past its service level.",
            },
            SerializerOptions);

        var read = WorkflowEventReader.Read(payload);

        var alert = Assert.IsType<ExecutiveAlertRaisedEvent>(read);
        Assert.Equal(instanceId, alert.InstanceId);
        Assert.Equal("warning", alert.Severity);
    }

    [Fact]
    public void The_state_of_a_workflow_is_read_out_of_its_payload()
    {
        var instanceId = Guid.NewGuid();

        var payload = JsonSerializer.SerializeToElement(
            new WorkflowStatusChangedEvent
            {
                EventType = nameof(WorkflowStatusChangedEvent),
                InstanceId = instanceId,
                Status = WorkflowManager.Client.Contracts.Workflows.WorkflowStatus.Completed,
            },
            SerializerOptions);

        var read = WorkflowEventReader.Read(payload);

        var changed = Assert.IsType<WorkflowStatusChangedEvent>(read);
        Assert.Equal(instanceId, changed.InstanceId);
        Assert.Equal(WorkflowManager.Client.Contracts.Workflows.WorkflowStatus.Completed, changed.Status);
    }

    [Fact]
    public void A_payload_with_an_unknown_event_is_refused()
    {
        var payload = JsonSerializer.SerializeToElement(
            new { eventType = "SomethingElse", instanceId = Guid.NewGuid() },
            SerializerOptions);

        Assert.Throws<InvalidOperationException>(() => WorkflowEventReader.Read(payload));
    }
}
