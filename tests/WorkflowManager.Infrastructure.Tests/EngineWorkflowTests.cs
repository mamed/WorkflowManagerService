using Elsa.Workflows.Activities.Flowchart.Activities;
using Elsa.Workflows.Management;
using Elsa.Workflows.Runtime;
using Microsoft.Extensions.Logging.Abstractions;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Engines.Elsa;
using EngineWorkflowStatus = Elsa.Workflows.WorkflowStatus;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// A definition's payload is a workflow of the engine. These tests prove that the engine
/// reads such a payload and that the platform can publish a definition to it.
/// </summary>
public class EngineWorkflowTests
{
    /// <summary>
    /// The engine reads back the payload it wrote itself.
    /// </summary>
    [PostgresFact]
    public async Task A_payload_the_engine_wrote_is_read_again()
    {
        await using var engine = await EngineHost.StartAsync();

        var payload = engine.WriteWorkflow("invoice-approval");

        var workflow = engine.ReadWorkflow(payload);

        Assert.IsType<Flowchart>(workflow.Root);
        Assert.Equal("invoice-approval", workflow.Identity.DefinitionId);
    }

    /// <summary>
    /// The platform hands a definition to the engine, and the engine runs it when the
    /// platform drives it with a step.
    /// </summary>
    [PostgresFact]
    public async Task A_definition_of_the_platform_runs_in_the_engine()
    {
        await using var engine = await EngineHost.StartAsync();

        var payload = engine.WriteWorkflow("invoice-approval");

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            version: 1,
            name: "Invoice approval",
            description: "An approval of an invoice.",
            definitionPayload: payload,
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

        var adapter = engine.CreateAdapter();

        var engineInstanceId = await adapter.StartAsync(definition, instance, default);

        Assert.False(string.IsNullOrWhiteSpace(engineInstanceId));

        // The engine's workflow waits: the platform drives it with its steps, so the
        // platform can park the instance on a gate while the engine is alive.
        Assert.Equal(EngineWorkflowStatus.Running, await engine.StatusOf(engineInstanceId));

        // The platform advances it, and the engine runs the workflow to the end.
        instance.AttachEngineInstance(engineInstanceId);

        var outcome = await adapter.AdvanceAsync(instance, "review", new Dictionary<string, string?>(), default);

        Assert.Equal(EngineExecutionStatus.Completed, outcome.Status);
        Assert.Equal(EngineWorkflowStatus.Finished, await engine.StatusOf(engineInstanceId));
    }

    /// <summary>
    /// A workflow that ended without running - a gate that was rejected - has its engine
    /// workflow stopped. Without this the engine's workflow waits for a platform that
    /// will never come.
    /// </summary>
    [PostgresFact]
    public async Task The_engine_workflow_of_an_instance_that_ended_is_stopped()
    {
        await using var engine = await EngineHost.StartAsync();

        var payload = engine.WriteWorkflow("invoice-approval");

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            version: 1,
            name: "Invoice approval",
            description: "An approval of an invoice.",
            definitionPayload: payload,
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

        var adapter = engine.CreateAdapter();

        var engineInstanceId = await adapter.StartAsync(definition, instance, default);

        instance.AttachEngineInstance(engineInstanceId);

        await adapter.CancelAsync(instance, "The approval was rejected.", default);

        Assert.Equal(EngineWorkflowStatus.Finished, await engine.StatusOf(engineInstanceId));
    }

    /// <summary>
    /// The engine has no workflow for an instance whose id was never stored: the engine
    /// has no opinion, and the platform keeps its own state instead of failing.
    /// </summary>
    [PostgresFact]
    public async Task An_instance_without_a_workflow_in_the_engine_keeps_its_own_state()
    {
        await using var engine = await EngineHost.StartAsync();

        var payload = engine.WriteWorkflow("invoice-approval");

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            version: 1,
            name: "Invoice approval",
            description: "An approval of an invoice.",
            definitionPayload: payload,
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

        // The id of a workflow the engine never created.
        instance.AttachEngineInstance("a-workflow-the-engine-never-created");
        var adapter = engine.CreateAdapter();

        var outcome = await adapter.AdvanceAsync(instance, "review", new Dictionary<string, string?>(), default);

        Assert.Equal(EngineExecutionStatus.Unknown, outcome.Status);
    }

    /// <summary>
    /// Two tenants publish the same key and the same version: the engine holds the
    /// definitions of the one apart, and each of them runs its own.
    /// </summary>
    [PostgresFact]
    public async Task Two_tenants_publish_the_same_key_and_run_their_own_definition()
    {
        await using var engine = await EngineHost.StartAsync();

        var adapter = engine.CreateAdapter();

        var first = await StartAsync(engine, adapter, "tenant-1", "invoice-approval");
        var second = await StartAsync(engine, adapter, "tenant-2", "invoice-approval");

        // The definitions of the two tenants are two definitions of the engine.
        Assert.NotEqual(first, second);

        var definitions = engine.Get<IWorkflowDefinitionService>();

        var firstDefinition = await definitions.FindWorkflowDefinitionAsync(
            "tenant-1:invoice-approval",
            Elsa.Common.Models.VersionOptions.SpecificVersion(1),
            default);

        var secondDefinition = await definitions.FindWorkflowDefinitionAsync(
            "tenant-2:invoice-approval",
            Elsa.Common.Models.VersionOptions.SpecificVersion(1),
            default);

        Assert.NotNull(firstDefinition);
        Assert.NotNull(secondDefinition);

        // The definitions of the two tenants are two definitions of the engine, and each
        // of them is found under the id of its own tenant.
        Assert.NotEqual(firstDefinition.Id, secondDefinition.Id);
        Assert.Equal("tenant-1:invoice-approval", firstDefinition.DefinitionId);
        Assert.Equal("tenant-2:invoice-approval", secondDefinition.DefinitionId);
    }

    /// <summary>
    /// A payload that names no identity is published all the same: the identity belongs
    /// to the platform and not to the payload.
    /// </summary>
    [PostgresFact]
    public async Task A_version_without_an_identity_is_published()
    {
        await using var engine = await EngineHost.StartAsync();

        var adapter = engine.CreateAdapter();

        var payload = engine.WriteWorkflow("invoice-approval");

        var definition = WorkflowDefinition.Create(
            "invoice-approval",
            version: 2,
            name: "Invoice approval",
            description: "An approval of an invoice.",
            definitionPayload: payload,
            tenantId: "tenant-1",
            createdAtUtc: DateTimeOffset.UtcNow);

        var instance = WorkflowInstance.Create(
            definition,
            initiatedByUserId: "user-1",
            correlationId: "correlation-2",
            externalEntityType: null,
            externalEntityId: null,
            createdAtUtc: DateTimeOffset.UtcNow);

        instance.Start(DateTimeOffset.UtcNow);

        var engineInstanceId = await adapter.StartAsync(definition, instance, default);

        Assert.False(string.IsNullOrWhiteSpace(engineInstanceId));

        var definitions = engine.Get<IWorkflowDefinitionService>();

        var stored = await definitions.FindWorkflowDefinitionAsync(
            "tenant-1:invoice-approval",
            Elsa.Common.Models.VersionOptions.SpecificVersion(2),
            default);

        Assert.NotNull(stored);
        Assert.Equal("tenant-1:invoice-approval:v2", stored.Id);
    }

    private static async Task<string> StartAsync(
        EngineHost engine,
        ElsaWorkflowEngineAdapter adapter,
        string tenantId,
        string key)
    {
        var payload = engine.WriteWorkflow(key);

        var definition = WorkflowDefinition.Create(
            key,
            version: 1,
            name: "Invoice approval",
            description: "An approval of an invoice.",
            definitionPayload: payload,
            tenantId: tenantId,
            createdAtUtc: DateTimeOffset.UtcNow);

        var instance = WorkflowInstance.Create(
            definition,
            initiatedByUserId: "user-1",
            correlationId: $"correlation-{tenantId}",
            externalEntityType: null,
            externalEntityId: null,
            createdAtUtc: DateTimeOffset.UtcNow);

        instance.Start(DateTimeOffset.UtcNow);

        return await adapter.StartAsync(definition, instance, default);
    }
}
