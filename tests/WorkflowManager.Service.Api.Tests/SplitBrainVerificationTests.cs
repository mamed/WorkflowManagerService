using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The switch that arms the failure of the commit of one request.
/// </summary>
public sealed class CommitFaultSwitch
{
    /// <summary>
    /// Whether the next commit fails. The switch fires once: a request that failed does
    /// not have to be armed again to fail a second time.
    /// </summary>
    public bool FailNextCommit { get; set; }
}

/// <summary>
/// The unit of work of the host, with a commit that can be made to fail on demand.
/// </summary>
/// <remarks>
/// The decorator does the work of the real unit of work - the write of the request and
/// the transaction around it - and fails only the commit. The failure happens before the
/// engine is driven: the platform commits its decision first, and a commit that fails
/// leaves the engine behind - which is the window the finding F-018 is about.
/// </remarks>
public sealed class FaultInjectingUnitOfWork : IUnitOfWork, IAsyncDisposable, IDisposable
{
    private readonly UnitOfWork _inner;
    private readonly CommitFaultSwitch _fault;

    public FaultInjectingUnitOfWork(WorkflowManagerDbContext context, CommitFaultSwitch fault)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(fault);

        _inner = new UnitOfWork(context);
        _fault = fault;
    }

    public Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        if (_fault.FailNextCommit)
        {
            _fault.FailNextCommit = false;

            throw new InvalidOperationException(
                "The commit of the request failed: the fault was injected by the test.");
        }

        return _inner.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Undoes the write of a request that did not commit.
    /// </summary>
    public ValueTask DisposeAsync() => _inner.DisposeAsync();

    /// <summary>
    /// Undoes the write of a request that did not commit, for a host that disposes its
    /// scopes synchronously.
    /// </summary>
    public void Dispose() => _inner.Dispose();
}

/// <summary>
/// The API of the tests, with a commit that can be made to fail.
/// </summary>
public sealed class SplitBrainApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureServices(services =>
        {
            services.AddSingleton<CommitFaultSwitch>();
            services.AddScoped<IUnitOfWork, FaultInjectingUnitOfWork>();
        });
    }
}

/// <summary>
/// The split-brain of the two schemas: the engine runs the workflow and the platform
/// does not hear of it.
/// </summary>
/// <remarks>
/// The engine keeps its own tables and writes them with its own transaction, so a
/// request that fails after the engine has run leaves the engine ahead of the platform:
/// the engine's workflow is over, and the platform still waits for a decision that was
/// never written. The finding F-018 is the hypothesis of that split.
///
/// The platform commits its decision first and drives the engine afterwards, so the
/// window is gone: a commit that fails happens before the engine is driven, and the two
/// schemas stay together. This test injects the failure of the commit and looks at both
/// schemas afterwards.
/// </remarks>
public sealed class SplitBrainVerificationTests : IClassFixture<SplitBrainApiFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly SplitBrainApiFactory _factory;

    public SplitBrainVerificationTests(SplitBrainApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_commit_that_fails_before_the_engine_is_driven_leaves_the_two_schemas_together()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Request");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide");

        var definitionResponse = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = "tenant-1",
        });

        Assert.Equal(HttpStatusCode.Created, definitionResponse.StatusCode);

        var definition = await definitionResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var definitionId = definition.GetProperty("id").GetGuid();

        var instanceResponse = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "correlation-1",
            tenantId = "tenant-1",
        });

        var instanceBody = await instanceResponse.Content.ReadAsStringAsync();

        Assert.True(
            instanceResponse.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)instanceResponse.StatusCode}: {instanceBody}");

        var instance = await instanceResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var instanceId = instance.GetProperty("instanceId").GetGuid();

        // The gate: the platform parks the instance and waits for a decision.
        var gateResponse = await client.PostAsJsonAsync("/api/v1/approvals", new
        {
            instanceId,
            stepKey = "review",
            assignedUserId = "user-1",
        });

        var gateBody = await gateResponse.Content.ReadAsStringAsync();

        Assert.True(
            gateResponse.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)gateResponse.StatusCode}: {gateBody}");

        var gate = await gateResponse.Content.ReadFromJsonAsync<JsonElement>(SerializerOptions);
        var approvalTaskId = gate.GetProperty("approvalTaskId").GetGuid();

        // The engine's own instance, so the two schemas can be compared afterwards.
        var rows = _factory.Query(
            $"""select "EngineInstanceId" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Single(rows);

        var engineInstanceId = (string?)rows[0]["EngineInstanceId"];
        Assert.False(string.IsNullOrWhiteSpace(engineInstanceId));

        // Before the decision: the platform waits for the gate, and the engine's workflow
        // is alive but has not run - the platform drives it.
        var before = _factory.Query(
            $"""select "Status" from "Elsa"."WorkflowInstances" where "Id" = '{engineInstanceId}';""");

        Assert.Single(before);
        Assert.Equal("Running", (string?)before[0]["Status"]);

        // The commit of the next request fails - before the engine is driven.
        _factory.Services.GetRequiredService<CommitFaultSwitch>().FailNextCommit = true;

        var decisionResponse = await client.PostAsJsonAsync(
            $"/api/v1/mobile/approvals/{approvalTaskId}/decision",
            new { approved = true, notes = "looks good" });

        var decisionBody = await decisionResponse.Content.ReadAsStringAsync();

        Assert.True(
            decisionResponse.StatusCode == HttpStatusCode.InternalServerError,
            $"The service answered with {(int)decisionResponse.StatusCode}: {decisionBody}");

        // The platform rolled the request back: the instance waits for a decision that
        // was never written, and the gate is still pending.
        var platform = _factory.Query(
            $"""select "Status" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Single(platform);
        Assert.Equal("WaitingForApproval", (string?)platform[0]["Status"]);

        var tasks = _factory.Query(
            $"""select "Status" from workflow_mgr.approval_tasks where "Id" = '{approvalTaskId}';""");

        Assert.Single(tasks);
        Assert.Equal("Pending", (string?)tasks[0]["Status"]);

        // The engine kept its own tables, and it was never driven: its workflow waits for
        // the step of the platform that is not coming. The two schemas agree - the
        // platform waits for a decision, and the engine waits for the platform.
        var engine = _factory.Query(
            $"""select "Status", "SubStatus" from "Elsa"."WorkflowInstances" where "Id" = '{engineInstanceId}';""");

        Assert.Single(engine);
        Assert.Equal("Running", (string?)engine[0]["Status"]);
        Assert.NotEqual("Finished", (string?)engine[0]["SubStatus"]);
    }
}
