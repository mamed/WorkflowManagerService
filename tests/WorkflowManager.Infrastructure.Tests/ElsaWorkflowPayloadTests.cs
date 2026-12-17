using Elsa.Workflows.Management;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Engines.Elsa;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The payload of a definition is a workflow of the engine, in the engine's own format.
/// Only the engine can say whether it is readable, and the platform asks through a port.
/// </summary>
public class ElsaWorkflowPayloadTests
{
    /// <summary>
    /// A payload the engine wrote itself is a workflow the engine can run.
    /// </summary>
    [PostgresFact]
    public async Task A_payload_the_engine_wrote_is_valid()
    {
        await using var engine = await EngineHost.StartAsync();

        var validator = new ElsaWorkflowPayloadValidator(engine.Get<IWorkflowSerializer>());

        var validation = await validator.ValidateAsync(engine.WriteWorkflow("invoice-approval"), default);

        Assert.True(validation.IsValid);
        Assert.Null(validation.Reason);
    }

    /// <summary>
    /// A payload without an activity is not a workflow: the engine has nothing to run,
    /// and it says so with an empty reference deep inside its own serializer.
    /// </summary>
    [PostgresFact]
    public async Task A_payload_without_an_activity_is_not_valid()
    {
        await using var engine = await EngineHost.StartAsync();

        var validator = new ElsaWorkflowPayloadValidator(engine.Get<IWorkflowSerializer>());

        var validation = await validator.ValidateAsync("{}", default);

        Assert.False(validation.IsValid);
        Assert.Contains("activity", validation.Reason!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A payload that is not JSON at all is not a workflow either, and the reason carries
    /// what the engine's own reader said about it.
    /// </summary>
    [PostgresFact]
    public async Task A_payload_that_is_not_json_is_not_valid()
    {
        await using var engine = await EngineHost.StartAsync();

        var validator = new ElsaWorkflowPayloadValidator(engine.Get<IWorkflowSerializer>());

        var validation = await validator.ValidateAsync("this is not a workflow", default);

        Assert.False(validation.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(validation.Reason));
    }

    /// <summary>
    /// An empty payload is not a workflow.
    /// </summary>
    [PostgresFact]
    public async Task An_empty_payload_is_not_valid()
    {
        await using var engine = await EngineHost.StartAsync();

        var validator = new ElsaWorkflowPayloadValidator(engine.Get<IWorkflowSerializer>());

        var validation = await validator.ValidateAsync("   ", default);

        Assert.False(validation.IsValid);
        Assert.Contains("empty", validation.Reason!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The adapter refuses a payload the engine cannot read, instead of handing it to the
    /// engine and letting the engine fail on it with an empty reference.
    /// </summary>
    [PostgresFact]
    public async Task The_adapter_refuses_a_payload_the_engine_cannot_read()
    {
        await using var engine = await EngineHost.StartAsync();

        var definition = WorkflowDefinition.Create(
            "broken-approval",
            version: 1,
            name: "Broken approval",
            description: "A definition the engine cannot read.",
            definitionPayload: "{}",
            tenantId: "tenant-1",
            createdAtUtc: DateTimeOffset.UtcNow);

        var instance = WorkflowInstance.Create(
            definition,
            initiatedByUserId: "user-1",
            correlationId: "correlation-1",
            externalEntityType: null,
            externalEntityId: null,
            createdAtUtc: DateTimeOffset.UtcNow);

        instance.Start(DateTimeOffset.UtcNow);

        var failure = await Assert.ThrowsAsync<WorkflowDefinitionPayloadException>(
            () => engine.CreateAdapter().StartAsync(definition, instance, default));

        Assert.Contains("activity", failure.Reason, StringComparison.OrdinalIgnoreCase);
    }
}
