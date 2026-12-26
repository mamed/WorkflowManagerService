using System.Text.Json;
using WorkflowManager.Client.Contracts.Workflows;

namespace WorkflowManager.Client.Contracts.Tests;

/// <summary>
/// The instance of a workflow is read by the CMS, and the wire carries the names of the
/// frozen contract of the boundary.
/// </summary>
public class WorkflowInstanceDtoTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void The_instance_carries_the_names_of_the_contract()
    {
        var instance = new WorkflowInstanceDto
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            DefinitionId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
            DefinitionVersion = 3,
            CorrespondenceId = "33333333-3333-3333-3333-333333333333",
            Status = WorkflowStatus.Running,
            EngineStatus = WorkflowStatus.WaitingForApproval,
            StartedAtUtc = DateTimeOffset.Parse("2026-12-26T10:00:00+00:00"),
            FinishedAtUtc = null,
            CorrelationId = "corr-1",
            ExternalEntityType = "Correspondence",
            ExternalEntityId = "33333333-3333-3333-3333-333333333333",
            CurrentStepKey = "the-wait",
            InitiatedByUserId = "user-1",
            TenantId = "tenant-1",
        };

        var json = JsonSerializer.Serialize(instance, SerializerOptions);

        using var body = JsonDocument.Parse(json);
        var root = body.RootElement;

        // The names of the contract.
        Assert.Equal("11111111-1111-1111-1111-111111111111", root.GetProperty("id").GetString());
        Assert.Equal("22222222-2222-2222-2222-222222222222", root.GetProperty("definition_id").GetString());
        Assert.Equal(3, root.GetProperty("definition_version").GetInt32());
        Assert.Equal("33333333-3333-3333-3333-333333333333", root.GetProperty("correspondence_id").GetString());
        Assert.StartsWith("2026-12-26", root.GetProperty("started_at_utc").GetString()!, StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("finished_at_utc").ValueKind);

        // The state of the contract is one of the three words, and the state of the
        // engine is the one of the engine.
        Assert.Equal("running", root.GetProperty("status").GetString());
        Assert.Equal("waiting_for_approval", root.GetProperty("engine_status").GetString());

        // The fields of the platform travel beside them, under the names of the
        // contract.
        Assert.Equal("corr-1", root.GetProperty("correlation_id").GetString());
        Assert.Equal("the-wait", root.GetProperty("current_step_key").GetString());
        Assert.Equal("user-1", root.GetProperty("initiated_by_user_id").GetString());

        // The names the platform used before are not on the wire.
        Assert.False(root.TryGetProperty("createdAtUtc", out _));
        Assert.False(root.TryGetProperty("correlationId", out _));
    }

    [Fact]
    public void The_state_of_the_contract_is_read_back_as_an_enumeration()
    {
        var json = """
            {
              "id": "11111111-1111-1111-1111-111111111111",
              "definition_id": "22222222-2222-2222-2222-222222222222",
              "definition_version": 1,
              "status": "faulted",
              "engine_status": "cancelled"
            }
            """;

        var instance = JsonSerializer.Deserialize<WorkflowInstanceDto>(json, SerializerOptions);

        Assert.NotNull(instance);
        Assert.Equal(WorkflowStatus.Failed, instance!.Status);
        Assert.Equal(WorkflowStatus.Cancelled, instance.EngineStatus);
    }
}
