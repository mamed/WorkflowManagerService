using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Services;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Messages;
using Elsa.Workflows;
using WorkflowManager.Core.Abstractions;
using ElsaVersionOptions = Elsa.Common.Models.VersionOptions;
using ElsaWorkflowDefinition = Elsa.Workflows.Management.Entities.WorkflowDefinition;
using CoreWorkflowDefinition = WorkflowManager.Core.Workflows.WorkflowDefinition;
using CoreWorkflowInstance = WorkflowManager.Core.Workflows.WorkflowInstance;

namespace WorkflowManager.Infrastructure.Engines.Elsa;

/// <summary>
/// The workflow engine behind the domain. Elsa types stay inside this adapter: the domain
/// only sees <see cref="IWorkflowEngineAdapter"/> and its engine-neutral status enum.
/// </summary>
/// <remarks>
/// Elsa 3.5 exposes the client API (<c>IWorkflowRuntime.CreateClientAsync</c>) as the
/// supported way to drive a workflow; the older <c>StartWorkflowAsync</c> entry points are
/// obsolete.
/// </remarks>
public sealed class ElsaWorkflowEngineAdapter(
    IWorkflowRuntime runtime,
    IWorkflowDefinitionService definitionService,
    IWorkflowDefinitionStorePopulator definitionStore,
    IWorkflowSerializer serializer)
    : IWorkflowEngineAdapter
{
    /// <summary>The input key that carries the platform instance id into the engine.</summary>
    public const string InstanceIdInputKey = "workflowInstanceId";

    public async Task<string> StartAsync(
        CoreWorkflowDefinition definition,
        CoreWorkflowInstance instance,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(instance);

        var stored = await EnsureDefinitionAsync(definition, cancellationToken);

        var client = await runtime.CreateClientAsync(cancellationToken);

        // The workflow of the engine is created and waits: the platform drives it with its
        // steps, so the engine's workflow has to be alive while the platform parks the
        // instance on a gate. Running it here would leave the platform with a workflow
        // that is over before the first gate is raised.
        var response = await client.CreateInstanceAsync(
            new CreateWorkflowInstanceRequest
            {
                WorkflowDefinitionHandle = new WorkflowDefinitionHandle
                {
                    DefinitionId = stored.DefinitionId,
                    VersionOptions = ElsaVersionOptions.SpecificVersion(definition.Version),
                },
                CorrelationId = instance.CorrelationId,
                Input = new Dictionary<string, object>
                {
                    [InstanceIdInputKey] = instance.Id.ToString(),
                    ["tenantId"] = instance.TenantId,
                    ["correlationId"] = instance.CorrelationId,
                },
            },
            cancellationToken);

        // The workflow has not run yet, so there is no outcome to check: the client holds
        // the id of the instance it created.
        return client.WorkflowInstanceId;
    }

    public async Task AdvanceAsync(
        CoreWorkflowInstance instance,
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentException.ThrowIfNullOrWhiteSpace(stepKey);

        var input = new Dictionary<string, object>
        {
            ["stepKey"] = stepKey,
        };

        foreach (var entry in context)
        {
            input[entry.Key] = entry.Value ?? string.Empty;
        }

        var client = await runtime.CreateClientAsync(instance.RequireEngineInstance(), cancellationToken);

        var response = await client.RunInstanceAsync(
            new RunWorkflowInstanceRequest { Input = input },
            cancellationToken);

        ThrowIfFaulted(response);
    }

    public async Task ResumeAsync(
        CoreWorkflowInstance instance,
        string signal,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);

        var client = await runtime.CreateClientAsync(instance.RequireEngineInstance(), cancellationToken);

        var response = await client.RunInstanceAsync(
            new RunWorkflowInstanceRequest
            {
                Input = new Dictionary<string, object>
                {
                    ["signal"] = signal ?? string.Empty,
                },
            },
            cancellationToken);

        ThrowIfFaulted(response);
    }

    public async Task<EngineExecutionStatus> GetExecutionStatusAsync(
        string engineInstanceId,
        CancellationToken cancellationToken)
    {
        var client = await runtime.CreateClientAsync(engineInstanceId, cancellationToken);
        var state = await client.ExportStateAsync(cancellationToken);

        return (state.Status, state.SubStatus) switch
        {
            (WorkflowStatus.Running, WorkflowSubStatus.Suspended) => EngineExecutionStatus.Suspended,
            (WorkflowStatus.Running, WorkflowSubStatus.Faulted) => EngineExecutionStatus.Faulted,
            (WorkflowStatus.Running, _) => EngineExecutionStatus.Running,
            (WorkflowStatus.Finished, WorkflowSubStatus.Faulted) => EngineExecutionStatus.Faulted,
            (WorkflowStatus.Finished, _) => EngineExecutionStatus.Completed,
            _ => EngineExecutionStatus.Unknown,
        };
    }

    /// <summary>
    /// Publishes the platform's definition to Elsa once and returns the stored definition.
    /// </summary>
    private async Task<ElsaWorkflowDefinition> EnsureDefinitionAsync(
        CoreWorkflowDefinition definition,
        CancellationToken cancellationToken)
    {
        var existing = await definitionService.FindWorkflowDefinitionAsync(
            definition.Key,
            ElsaVersionOptions.SpecificVersion(definition.Version),
            cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        // The payload is the serialized Elsa workflow; the serializer is Elsa's own, so the
        // engine sees exactly what it wrote.
        var workflow = serializer.Deserialize(definition.DefinitionPayload);

        workflow.Identity = new WorkflowIdentity(
            definition.Key,
            definition.Version,
            workflow.Identity?.Id ?? definition.Key,
            workflow.Identity?.TenantId);

        workflow.WorkflowMetadata = new WorkflowMetadata(
            definition.Name,
            definition.Description,
            definition.CreatedAtUtc,
            workflow.WorkflowMetadata?.ToolVersion ?? new Version(1, 0));

        return await definitionStore.AddAsync(
            new MaterializedWorkflow(workflow, "WorkflowManager", "Json", new { }),
            cancellationToken);
    }

    private static void ThrowIfFaulted(RunWorkflowInstanceResponse response)
    {
        if (response.Status != WorkflowStatus.Finished || response.SubStatus != WorkflowSubStatus.Faulted)
        {
            return;
        }

        var incident = response.Incidents.FirstOrDefault();
        var reason = incident?.Exception?.Message ?? "The workflow engine reported a faulted execution.";

        throw new InvalidOperationException($"The workflow engine reported a fault: {reason}");
    }
}
