using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The audit trail of the platform. Every request leaves a record - the ones that were
/// refused as well - and the record says what was changed.
/// </summary>
public class AuditTrailTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public AuditTrailTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_request_leaves_a_record_that_says_what_was_changed()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");

        var definition = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        var definitionBody = await definition.Content.ReadAsStringAsync();

        Assert.True(
            definition.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)definition.StatusCode}: {definitionBody}");

        var definitionId = JsonSerializer.Deserialize<JsonElement>(definitionBody)
            .GetProperty("id").GetString();

        await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "corr-audit",
            externalEntityType = "Task",
            externalEntityId = "1042",
            tenantId = ApiFactory.TenantId,
        });

        // The record of the request that started the workflow.
        var records = _factory.Query(
            """
            select "Action", "Outcome", "ActorUserId", "Metadata"
            from workflow_mgr.audit_events
            where "Action" = 'Workflow.Instance.Start';
            """);

        var record = Assert.Single(records);

        Assert.Equal("Succeeded", record["Outcome"]);
        Assert.Equal("user-1", record["ActorUserId"]);

        // The record says what was changed: the definition, the correlation and the entity
        // of the upper system the workflow runs for.
        var metadata = JsonSerializer.Deserialize<JsonElement>((string)record["Metadata"]!);

        Assert.Equal(definitionId, metadata.GetProperty("definitionId").GetString());
        Assert.Equal("corr-audit", metadata.GetProperty("correlationId").GetString());
        Assert.Equal("Task:1042", metadata.GetProperty("externalEntity").GetString());
    }

    [PostgresFact]
    public async Task The_record_of_a_cancellation_says_what_was_changed()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Cancel");

        var definition = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        var definitionId = JsonSerializer.Deserialize<JsonElement>(await definition.Content.ReadAsStringAsync())
            .GetProperty("id").GetString();

        var started = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "corr-cancel",
            tenantId = ApiFactory.TenantId,
        });

        var instanceId = JsonSerializer.Deserialize<JsonElement>(await started.Content.ReadAsStringAsync())
            .GetProperty("instanceId").GetString();

        var reason = "the invoice was paid elsewhere";

        await client.PostAsJsonAsync(
            $"/api/v1/workflow-instances/{instanceId}/cancel",
            new { reason });

        var records = _factory.Query(
            """
            select "Metadata"
            from workflow_mgr.audit_events
            where "Action" = 'Workflow.Instance.Cancel';
            """);

        var metadata = JsonSerializer.Deserialize<JsonElement>((string)Assert.Single(records)["Metadata"]!);

        Assert.Equal("cancelled", metadata.GetProperty("decision").GetString());
        Assert.Equal(reason.Length.ToString(), metadata.GetProperty("reasonLength").GetString());
    }

    [PostgresFact]
    public async Task The_trail_is_read_through_the_api()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Audit.Read");

        await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        // The trail is read through the API: the records of the tenant, newest first.
        var response = await client.GetAsync("/api/v1/audit?pageSize=10");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        var record = page.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("action").GetString() == "Workflow.Definition.Create");

        Assert.Equal("Succeeded", record.GetProperty("outcome").GetString());
        Assert.Equal("user-1", record.GetProperty("actorUserId").GetString());
        Assert.Equal("invoice-approval", record.GetProperty("metadata").GetProperty("key").GetString());
    }

    [PostgresFact]
    public async Task A_record_of_the_trail_carries_its_id_and_its_moment()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Audit.Read");

        await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "invoice-approval",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        var response = await client.GetAsync("/api/v1/audit?pageSize=10");
        var page = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        var record = page.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("action").GetString() == "Workflow.Definition.Create");

        // The trail is split into one partition per month, and the key of a record is
        // the record and the moment of it. The moment and the id of a record are still
        // served, so a caller that points at a record finds it.
        Assert.True(Guid.TryParse(record.GetProperty("eventId").GetString(), out _));
        Assert.True(record.GetProperty("timestampUtc").GetDateTime() > DateTime.UtcNow.AddHours(-1));
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_read_the_trail()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller may read the definitions of the tenant, but the trail of the tenant
        // says who did what - it is not for everybody.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.GetAsync("/api/v1/audit");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_request_that_names_no_resource_of_its_own_still_leaves_a_record()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.AiRun");

        // The list of the runs touches no run of its own - it reads the collection - so
        // the record names the collection the list belongs to.
        var response = await client.GetAsync("/api/v1/ai-runs");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var records = _factory.Query(
            """
            select "ResourceId", "Outcome"
            from workflow_mgr.audit_events
            where "Action" = 'ai.runs_listed';
            """);

        var record = Assert.Single(records);

        Assert.Equal("ai-runs", record["ResourceId"]);
        Assert.Equal("Succeeded", record["Outcome"]);
    }

    [PostgresFact]
    public async Task A_refused_request_leaves_a_record_that_says_why()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller may read the definitions, but it may not start a workflow.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId = Guid.NewGuid(),
            correlationId = "corr-denied",
            tenantId = ApiFactory.TenantId,
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // The refusal leaves a record: the trail says who was refused and why.
        var records = _factory.Query(
            """
            select "Outcome", "Metadata"
            from workflow_mgr.audit_events
            where "Action" = 'Workflow.Instance.Start';
            """);

        var record = Assert.Single(records);

        Assert.Equal("Denied", record["Outcome"]);

        var metadata = JsonSerializer.Deserialize<JsonElement>((string)record["Metadata"]!);

        Assert.Contains("Permission", metadata.GetProperty("reason").GetString()!, StringComparison.Ordinal);
    }
}
