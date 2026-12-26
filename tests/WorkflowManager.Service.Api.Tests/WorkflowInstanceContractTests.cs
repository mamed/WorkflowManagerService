using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The instances of the platform are read through the boundary of the CMS, so the
/// answers carry the names of the frozen contract and not the names the platform used
/// before.
/// </summary>
/// <remarks>
/// The contract of the boundary knows **three** states — <c>running</c>,
/// <c>completed</c> and <c>faulted</c> — and the domain knows seven, so the state of
/// the engine is carried beside the state of the contract. The **correspondence** of an
/// instance is the identifier of its external entity when that entity is a
/// correspondence, and it is never guessed the other way round.
/// </remarks>
public class WorkflowInstanceContractTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly ApiFactory _factory;

    public WorkflowInstanceContractTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_list_of_the_instances_answers_the_names_of_the_contract()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var response = await client.GetAsync("/api/v1/workflow-instances");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        // The page of the contract: the items, the page, the count and the flag.
        Assert.Equal(JsonValueKind.Array, body.GetProperty("items").ValueKind);
        Assert.Equal(1, body.GetProperty("page_number").GetInt32());
        Assert.Equal(50, body.GetProperty("page_size").GetInt32());
        Assert.Equal(0, body.GetProperty("total_count").GetInt32());
        Assert.False(body.GetProperty("has_more").GetBoolean());
    }

    [PostgresFact]
    public async Task The_instances_of_the_tenant_are_listed_without_a_correlation_id()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var definitionId = await ADefinition(client);

        await AnInstance(client, definitionId, "corr-tenant-list");

        var response = await client.GetAsync("/api/v1/workflow-instances");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        Assert.Equal(1, body.GetProperty("total_count").GetInt32());

        var instance = body.GetProperty("items").EnumerateArray().Single();

        // The names of the contract, and not the names the platform used before.
        Assert.Equal("corr-tenant-list", instance.GetProperty("correlation_id").GetString());
        Assert.True(instance.TryGetProperty("started_at_utc", out _));
        Assert.True(instance.TryGetProperty("finished_at_utc", out _));
        Assert.True(instance.TryGetProperty("engine_status", out _));
        Assert.True(instance.TryGetProperty("current_step_key", out _));
        Assert.False(instance.TryGetProperty("createdAtUtc", out _));
        Assert.False(instance.TryGetProperty("correlationId", out _));
    }

    [PostgresFact]
    public async Task The_state_of_an_instance_is_the_word_of_the_contract()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var definitionId = await ADefinition(client);

        var instanceId = await AnInstance(client, definitionId, "corr-state");

        var response = await client.GetAsync($"/api/v1/workflow-instances/{instanceId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var instance = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        // The state of the contract is the word of the contract.
        Assert.Equal("running", instance.GetProperty("status").GetString());

        // The state of the engine is carried beside it, in the spelling of the payload.
        Assert.Equal("running", instance.GetProperty("engine_status").GetString());
    }

    [PostgresFact]
    public async Task The_state_of_an_instance_that_was_cancelled_is_faulted()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Cancel");

        var definitionId = await ADefinition(client);

        var instanceId = await AnInstance(client, definitionId, "corr-cancelled");

        var cancelled = await client.PostAsJsonAsync(
            $"/api/v1/workflow-instances/{instanceId}/cancel",
            new { reason = "the invoice was paid elsewhere" });

        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);

        var instance = await TheInstance(client, instanceId);

        // The state of the contract: an instance that ended badly is 'faulted'.
        Assert.Equal("faulted", instance.GetProperty("status").GetString());

        // The state of the engine beside it: the engine says what happened.
        Assert.Equal("cancelled", instance.GetProperty("engine_status").GetString());
    }

    [PostgresFact]
    public async Task The_correspondence_of_an_instance_is_answered_only_for_a_correspondence()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var definitionId = await ADefinition(client);

        var correspondenceId = Guid.NewGuid();

        var ofACorrespondence = await AnInstance(
            client,
            definitionId,
            "corr-of-a-correspondence",
            "Correspondence",
            correspondenceId.ToString());

        var ofSomethingElse = await AnInstance(
            client,
            definitionId,
            "corr-of-a-task",
            "Task",
            "1042");

        var ofACorrespondenceBody = await TheInstance(client, ofACorrespondence);

        Assert.Equal(correspondenceId.ToString(), ofACorrespondenceBody.GetProperty("correspondence_id").GetString());

        var ofSomethingElseBody = await TheInstance(client, ofSomethingElse);

        // An instance of another kind names no correspondence: the platform never guesses
        // the other way round.
        Assert.Equal(JsonValueKind.Null, ofSomethingElseBody.GetProperty("correspondence_id").ValueKind);
    }

    [PostgresFact]
    public async Task The_correlation_id_filters_the_list_of_the_instances()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var definitionId = await ADefinition(client);

        await AnInstance(client, definitionId, "corr-of-one-operation");
        await AnInstance(client, definitionId, "corr-of-another-operation");

        var response = await client.GetAsync("/api/v1/workflow-instances?correlationId=corr-of-one-operation");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        Assert.Equal(1, body.GetProperty("total_count").GetInt32());
        Assert.Equal(
            "corr-of-one-operation",
            body.GetProperty("items").EnumerateArray().Single().GetProperty("correlation_id").GetString());
    }

    [PostgresFact]
    public async Task The_page_of_the_instances_says_that_another_page_follows()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var definitionId = await ADefinition(client);

        await AnInstance(client, definitionId, "corr-page-one");
        await AnInstance(client, definitionId, "corr-page-two");

        var response = await client.GetAsync("/api/v1/workflow-instances?page_number=1&page_size=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.Equal(2, body.GetProperty("total_count").GetInt32());
        Assert.True(body.GetProperty("has_more").GetBoolean());
    }

    [PostgresFact]
    public async Task A_page_number_that_is_not_a_number_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var response = await client.GetAsync("/api/v1/workflow-instances?page_number=abc");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// A definition of the platform, so that an instance has something to run.
    /// </summary>
    /// <param name="client">The client of the caller.</param>
    private static async Task<Guid> ADefinition(HttpClient client)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = $"invoice-approval-{Guid.NewGuid()}",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return Guid.Parse(JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetString()!);
    }

    /// <summary>
    /// An instance of the definition, and its identifier.
    /// </summary>
    /// <param name="client">The client of the caller.</param>
    /// <param name="definitionId">The definition the instance runs.</param>
    /// <param name="correlationId">The operation the instance belongs to.</param>
    /// <param name="externalEntityType">The kind of the entity the instance is pinned to.</param>
    /// <param name="externalEntityId">The identifier of that entity.</param>
    private static async Task<Guid> AnInstance(
        HttpClient client,
        Guid definitionId,
        string correlationId,
        string? externalEntityType = null,
        string? externalEntityId = null)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId,
            externalEntityType,
            externalEntityId,
            tenantId = ApiFactory.TenantId,
        });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return Guid.Parse(JsonSerializer.Deserialize<JsonElement>(body).GetProperty("instanceId").GetString()!);
    }

    /// <summary>
    /// One instance, as the boundary answers it.
    /// </summary>
    /// <param name="client">The client of the caller.</param>
    /// <param name="instanceId">The instance to read.</param>
    private static async Task<JsonElement> TheInstance(HttpClient client, Guid instanceId)
    {
        var response = await client.GetAsync($"/api/v1/workflow-instances/{instanceId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);
    }
}
