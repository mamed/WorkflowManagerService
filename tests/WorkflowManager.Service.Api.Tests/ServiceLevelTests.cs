using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The service level of a definition: the instances of the definition are due a while
/// after they began, and the check of the scheduler reports the ones that are late.
/// </summary>
public class ServiceLevelTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public ServiceLevelTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_definition_carries_its_service_level_and_its_instances_a_due_date()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var key = $"invoice-approval-{Guid.NewGuid()}";

        var definition = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key,
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            serviceLevelMinutes = 30,
            tenantId = ApiFactory.TenantId,
        });

        var definitionBody = await definition.Content.ReadAsStringAsync();

        Assert.True(
            definition.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)definition.StatusCode}: {definitionBody}");

        var definitionId = JsonSerializer.Deserialize<JsonElement>(definitionBody)
            .GetProperty("definitionId").GetString();

        // The definition answers with the service level it was given.
        var definitions = await client.GetFromJsonAsync<JsonElement>(
            "/api/v1/workflow-definitions?pageSize=10");

        var published = definitions.GetProperty("items").EnumerateArray()
            .Single(definition => definition.GetProperty("id").GetString() == definitionId);

        Assert.Equal(30, published.GetProperty("serviceLevelMinutes").GetInt32());

        // The instance of the definition is due half an hour after it began.
        var started = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "corr-sla",
            tenantId = ApiFactory.TenantId,
        });

        var startedBody = await started.Content.ReadAsStringAsync();

        Assert.True(
            started.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)started.StatusCode}: {startedBody}");

        var instanceId = JsonSerializer.Deserialize<JsonElement>(startedBody)
            .GetProperty("instanceId").GetString();

        var instances = _factory.Query(
            $"""select "DueAtUtc", "CreatedAtUtc" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        var due = (DateTime)instances[0]["DueAtUtc"]!;
        var created = (DateTime)instances[0]["CreatedAtUtc"]!;

        Assert.Equal(TimeSpan.FromMinutes(30), due - created);
    }

    [Fact]
    public async Task A_definition_without_a_service_level_has_no_due_date()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");

        var definition = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = $"invoice-approval-{Guid.NewGuid()}",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        var definitionBody = await definition.Content.ReadAsStringAsync();

        var definitionId = JsonSerializer.Deserialize<JsonElement>(definitionBody)
            .GetProperty("definitionId").GetString();

        var started = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "corr-no-sla",
            tenantId = ApiFactory.TenantId,
        });

        var startedBody = await started.Content.ReadAsStringAsync();

        var instanceId = JsonSerializer.Deserialize<JsonElement>(startedBody)
            .GetProperty("instanceId").GetString();

        var instances = _factory.Query(
            $"""select "DueAtUtc" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        // Without a service level the workflow has no due date and is never late.
        Assert.True(instances[0]["DueAtUtc"] is null || instances[0]["DueAtUtc"] is DBNull);
    }
}
