using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The payload of a definition is a workflow of the engine, in the engine's own format.
/// A definition the engine cannot read is refused when it is published, and a definition
/// that carries one anyway is refused when an instance of it is started.
/// </summary>
public class DefinitionPayloadTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public DefinitionPayloadTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_definition_the_engine_cannot_read_is_refused_when_it_is_published()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = $"broken-{Guid.NewGuid()}",
            name = "Broken",
            description = "A payload the engine cannot read.",
            definitionPayload = "{}",
            tenantId = ApiFactory.TenantId,
        });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());

        // The failure names the field and says what the engine made of the payload.
        var detail = error.GetProperty("details").EnumerateArray().Single();

        Assert.Equal("DefinitionPayload", detail.GetProperty("field").GetString());
        Assert.Contains("activity", detail.GetProperty("message").GetString()!, StringComparison.OrdinalIgnoreCase);

        // Nothing was published: a definition that could never run is not stored.
        var definitions = _factory.Query(
            """select count(*) as "count" from workflow_mgr.workflow_definitions;""");

        Assert.Equal(0L, (long)definitions[0]["count"]!);
    }

    [PostgresFact]
    public async Task A_key_that_is_already_published_is_a_conflict()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var key = $"duplicate-{Guid.NewGuid()}";

        var published = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key,
            name = "Duplicate",
            description = "The first publication of the key.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        Assert.Equal(HttpStatusCode.Created, published.StatusCode);

        var second = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key,
            name = "Duplicate",
            description = "The second publication of the key.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        var body = await second.Content.ReadAsStringAsync();

        Assert.True(
            second.StatusCode == HttpStatusCode.Conflict,
            $"The service answered with {(int)second.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("Conflict", error.GetProperty("code").GetString());

        // The key was published once: the second publication changed nothing.
        var definitions = _factory.Query(
            """select count(*) as "count" from workflow_mgr.workflow_definitions;""");

        Assert.Equal(1L, (long)definitions[0]["count"]!);
    }

    [PostgresFact]
    public async Task A_payload_that_is_not_json_is_refused_when_it_is_published()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = $"broken-{Guid.NewGuid()}",
            name = "Broken",
            description = "A payload that is not a workflow.",
            definitionPayload = "this is not a workflow",
            tenantId = ApiFactory.TenantId,
        });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
    }

    [PostgresFact]
    public async Task An_instance_of_a_definition_the_engine_cannot_read_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");

        // A definition published before the platform asked the engine about the payload.
        var definitionId = await PublishDefinitionWithABrokenPayloadAsync();

        var response = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "corr-broken",
            tenantId = ApiFactory.TenantId,
        });

        var body = await response.Content.ReadAsStringAsync();

        // The definition is the problem, not the request: the service says so, and it
        // says why, instead of failing with an empty reference.
        Assert.True(
            response.StatusCode == HttpStatusCode.Conflict,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var error = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("UnreadableDefinitionPayload", error.GetProperty("code").GetString());
        Assert.Contains("activity", error.GetProperty("message").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Publishes a definition whose payload the engine cannot read, the way a host that
    /// does not ask the engine would.
    /// </summary>
    private async Task<Guid> PublishDefinitionWithABrokenPayloadAsync()
    {
        using var scope = _factory.Services.CreateScope();

        var repository = scope.ServiceProvider.GetRequiredService<IWorkflowRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var definition = WorkflowDefinition.Create(
            $"broken-{Guid.NewGuid()}",
            version: 1,
            name: "Broken",
            description: "A payload the engine cannot read.",
            definitionPayload: "{}",
            tenantId: ApiFactory.TenantId,
            createdAtUtc: DateTimeOffset.UtcNow);

        await repository.SaveDefinitionAsync(definition, CancellationToken.None);
        await unitOfWork.CommitAsync(CancellationToken.None);

        return definition.Id;
    }
}
