using System.Net.Http.Json;
using System.Text.Json;
using WorkflowManager.Client.Contracts;
using WorkflowManager.Client.Contracts.Workflows;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The typed client of the contracts against the real host: the shapes it sends and the
/// shapes it reads have to be the ones the service answers with.
/// </summary>
public class TypedClientTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public TypedClientTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task The_client_publishes_a_definition_and_reads_it_back()
    {
        using var http = _factory.CreateAuthenticatedClient();

        var client = new WorkflowManagerClient(http);

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var key = $"invoice-approval-{Guid.NewGuid()}";

        var created = await client.CreateDefinitionAsync(new CreateWorkflowDefinitionRequest
        {
            Key = key,
            Name = "Invoice approval",
            Description = "An approval of an invoice.",
            DefinitionPayload = ApiTestData.Payload,
            TenantId = ApiFactory.TenantId,
        });

        // The client reads the definition the service published: an answer that carries
        // another shape leaves the caller with an empty definition.
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal(key, created.Key);
        Assert.Equal(1, created.Version);
        Assert.Equal("Invoice approval", created.Name);
        Assert.Equal(ApiFactory.TenantId, created.TenantId);

        // The list reads the same shape.
        var page = await client.ListDefinitionsAsync(ApiFactory.TenantId);

        var published = page.Items.Single(definition => definition.Id == created.Id);

        Assert.Equal(key, published.Key);
        Assert.Equal("Invoice approval", published.Name);
    }

    [Fact]
    public async Task The_client_starts_a_workflow_and_reads_its_state()
    {
        using var http = _factory.CreateAuthenticatedClient();

        var client = new WorkflowManagerClient(http);

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var definition = await client.CreateDefinitionAsync(new CreateWorkflowDefinitionRequest
        {
            Key = $"invoice-approval-{Guid.NewGuid()}",
            Name = "Invoice approval",
            Description = "An approval of an invoice.",
            DefinitionPayload = ApiTestData.Payload,
            TenantId = ApiFactory.TenantId,
        });

        var started = await client.StartWorkflowAsync(new StartWorkflowRequest
        {
            DefinitionId = definition.Id,
            CorrelationId = "corr-client",
            TenantId = ApiFactory.TenantId,
        });

        Assert.NotEqual(Guid.Empty, started.InstanceId);
        Assert.Equal("corr-client", started.CorrelationId);

        var state = await client.GetStatusAsync(new GetWorkflowStatusRequest
        {
            InstanceId = started.InstanceId,
            TenantId = ApiFactory.TenantId,
        });

        Assert.Equal(started.InstanceId, state.Id);
        Assert.Equal(WorkflowStatus.Running, state.Status);
    }
}
