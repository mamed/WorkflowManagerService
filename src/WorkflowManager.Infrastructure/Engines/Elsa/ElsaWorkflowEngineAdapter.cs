using Elsa.Workflows;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Services;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Exceptions;
using Elsa.Workflows.Runtime.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using CoreWorkflowDefinition = WorkflowManager.Core.Workflows.WorkflowDefinition;
using CoreWorkflowInstance = WorkflowManager.Core.Workflows.WorkflowInstance;
using ElsaVersionOptions = Elsa.Common.Models.VersionOptions;
using ElsaWorkflowDefinition = Elsa.Workflows.Management.Entities.WorkflowDefinition;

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
    IWorkflowInstanceManager instanceManager,
    IWorkflowSerializer serializer,
    ILogger<ElsaWorkflowEngineAdapter> logger)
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
        await client.CreateInstanceAsync(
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

    public async Task<EngineOutcome> AdvanceAsync(
        CoreWorkflowInstance instance,
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentException.ThrowIfNullOrWhiteSpace(stepKey);

        var input = new Dictionary<string, object>();

        foreach (var entry in context)
        {
            input[entry.Key] = entry.Value ?? string.Empty;
        }

        // The step is the platform's own: a context that carries a name of its own does
        // not take the place of the step that is being advanced.
        input["stepKey"] = stepKey;

        var client = await runtime.CreateClientAsync(instance.RequireEngineInstance(), cancellationToken);

        if (!await client.InstanceExistsAsync(cancellationToken))
        {
            return MissingWorkflow(instance);
        }

        var response = await client.RunInstanceAsync(
            new RunWorkflowInstanceRequest { Input = input },
            cancellationToken);

        return OutcomeOf(response);
    }

    public async Task<EngineOutcome> ResumeAsync(
        CoreWorkflowInstance instance,
        string signal,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);

        var client = await runtime.CreateClientAsync(instance.RequireEngineInstance(), cancellationToken);

        if (!await client.InstanceExistsAsync(cancellationToken))
        {
            return MissingWorkflow(instance);
        }

        var response = await client.RunInstanceAsync(
            new RunWorkflowInstanceRequest
            {
                Input = new Dictionary<string, object>
                {
                    ["signal"] = signal ?? string.Empty,
                },
            },
            cancellationToken);

        return OutcomeOf(response);
    }

    public async Task<bool> CancelAsync(
        CoreWorkflowInstance instance,
        string? reason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);

        // An instance that never reached the engine has no workflow to stop.
        if (string.IsNullOrWhiteSpace(instance.EngineInstanceId))
        {
            return true;
        }

        var client = await runtime.CreateClientAsync(instance.RequireEngineInstance(), cancellationToken);

        try
        {
            await client.CancelAsync(cancellationToken);
        }
        catch (WorkflowInstanceNotFoundException)
        {
            // The engine has no workflow for this instance: there is nothing to stop.
            logger.LogWarning(
                "The engine has no workflow {EngineInstanceId} for instance {InstanceId}; nothing was stopped.",
                instance.EngineInstanceId,
                instance.Id);
            return true;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // The decision of the platform is a fact and does not depend on the engine: a
            // workflow of the engine that could not be stopped is reported, not hidden.
            logger.LogWarning(
                failure,
                "The workflow {EngineInstanceId} of instance {InstanceId} could not be stopped.",
                instance.EngineInstanceId,
                instance.Id);
            return false;
        }

        logger.LogInformation(
            "The engine's workflow {EngineInstanceId} of instance {InstanceId} was stopped: {Reason}.",
            instance.EngineInstanceId,
            instance.Id,
            reason ?? "no reason given");

        return true;
    }

    public async Task<EngineState?> GetStateAsync(
        CoreWorkflowInstance instance,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);

        // An instance that never reached the engine has no workflow of its own.
        if (string.IsNullOrWhiteSpace(instance.EngineInstanceId))
        {
            return null;
        }

        var engineInstance = await instanceManager.FindByIdAsync(
            instance.EngineInstanceId,
            cancellationToken);

        if (engineInstance is null)
        {
            return null;
        }

        return new EngineState(
            EngineOutcomeMapper.Map(engineInstance.Status, engineInstance.SubStatus, null).Status,
            engineInstance.UpdatedAt);
    }

    /// <summary>
    /// Publishes the platform's definition to Elsa once and returns the stored definition.
    /// </summary>
    private async Task<ElsaWorkflowDefinition> EnsureDefinitionAsync(
        CoreWorkflowDefinition definition,
        CancellationToken cancellationToken)
    {
        // The definition belongs to a tenant: two tenants may publish the same key, and
        // the engine has to hold the definitions of the one apart.
        var definitionId = DefinitionIdOf(definition);

        var existing = await definitionService.FindWorkflowDefinitionAsync(
            definitionId,
            ElsaVersionOptions.SpecificVersion(definition.Version),
            cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        // The payload is the serialized Elsa workflow; the serializer is Elsa's own, so the
        // engine sees exactly what it wrote. A payload the engine cannot read is refused
        // here: the engine would fail on it with an empty reference deep inside its own
        // serializer, and the caller would learn nothing about the reason.
        if (!ElsaWorkflowPayload.TryRead(serializer, definition.DefinitionPayload, out var workflow, out var reason))
        {
            throw new WorkflowDefinitionPayloadException(reason!);
        }

        // The identity belongs to the platform: the payload does not name the definition,
        // and the engine looks the definition up by it.
        workflow.Identity = new WorkflowIdentity(
            definitionId,
            definition.Version,
            $"{definitionId}:v{definition.Version}",
            definition.TenantId);

        workflow.WorkflowMetadata = new WorkflowMetadata(
            definition.Name,
            definition.Description,
            definition.CreatedAtUtc,
            workflow.WorkflowMetadata?.ToolVersion ?? new Version(1, 0));

        try
        {
            return await definitionStore.AddAsync(
                new MaterializedWorkflow(workflow, "WorkflowManager", "Json", new { }),
                cancellationToken);
        }
        catch (DbUpdateException failure) when (IsUniqueConflict(failure))
        {
            // Another request published the same definition of the same tenant at the same
            // time: the definition is there, and the engine has to use the stored one
            // instead of failing the request that lost the race.
            var stored = await definitionService.FindWorkflowDefinitionAsync(
                definitionId,
                ElsaVersionOptions.SpecificVersion(definition.Version),
                cancellationToken);

            if (stored is not null)
            {
                return stored;
            }

            throw;
        }
    }

    /// <summary>
    /// Whether the failure is the database refusing a second row with the same key.
    /// </summary>
    private static bool IsUniqueConflict(DbUpdateException failure) =>
        failure.InnerException is PostgresException postgres &&
        postgres.SqlState == PostgresErrorCodes.UniqueViolation;

    /// <summary>
    /// The id the engine knows a definition by: the tenant and the key of the definition.
    /// </summary>
    /// <remarks>
    /// The key of a definition belongs to its tenant, so the id of the engine carries the
    /// tenant with it. Without it, the definition of one tenant would be found when
    /// another tenant looks its own up.
    /// </remarks>
    private static string DefinitionIdOf(CoreWorkflowDefinition definition) =>
        $"{definition.TenantId}:{definition.Key}";

    /// <summary>
    /// Reads the outcome of a run of the engine.
    /// </summary>
    private static EngineOutcome OutcomeOf(RunWorkflowInstanceResponse response)
    {
        var incident = response.Incidents.FirstOrDefault();

        return EngineOutcomeMapper.Map(
            response.Status,
            response.SubStatus,
            incident?.Exception?.Message);
    }

    /// <summary>
    /// The engine has no workflow for the instance: the engine has no opinion, and the
    /// platform keeps its own state.
    /// </summary>
    private EngineOutcome MissingWorkflow(CoreWorkflowInstance instance)
    {
        logger.LogWarning(
            "The engine has no workflow {EngineInstanceId} for instance {InstanceId}; the platform keeps its own state.",
            instance.EngineInstanceId,
            instance.Id);

        return EngineOutcome.Unknown;
    }
}
