using System.Net;
using System.Text.Json;
using Xunit;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The lists of the platform are read a page at a time, and a request that is missing a
/// parameter is answered with an error a client can read.
/// </summary>
public class PaginationApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly ApiFactory _factory;

    public PaginationApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_chain_of_a_resource_without_a_scope_is_answered_with_a_structured_error()
    {
        using var client = _factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/acl/WorkflowInstance/instance-1");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        Assert.Equal("ValidationFailed", error.GetProperty("code").GetString());
        Assert.NotEmpty(error.GetProperty("correlationId").GetString()!);

        var detail = error.GetProperty("details")[0];

        Assert.Equal("scope", detail.GetProperty("field").GetString());
        Assert.NotEmpty(detail.GetProperty("message").GetString()!);
    }

    [PostgresFact]
    public async Task The_instances_without_a_correlation_id_are_the_instances_of_the_tenant()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var response = await client.GetAsync("/api/v1/workflow-instances");

        // The correlation id is the filter of the list and not its condition: a request
        // that names none is the list of the instances of the tenant.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        Assert.Equal(JsonValueKind.Array, body.GetProperty("items").ValueKind);
        Assert.Equal(0, body.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task A_page_that_is_too_large_is_served_with_the_page_the_platform_serves()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.GetAsync("/api/v1/workflow-definitions?page_number=0&page_size=100000");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        // The page number starts at 1 and the page holds at most two hundred rows.
        Assert.Equal(1, body.GetProperty("page_number").GetInt32());
        Assert.Equal(200, body.GetProperty("page_size").GetInt32());
    }

    [PostgresFact]
    public async Task The_approvals_of_the_caller_are_answered_with_the_page_that_was_asked_for()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide");

        var response = await client.GetAsync("/api/v1/approvals/pending?pageNumber=2&pageSize=5");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        Assert.Equal(2, body.GetProperty("pageNumber").GetInt32());
        Assert.Equal(5, body.GetProperty("pageSize").GetInt32());
    }

    [PostgresFact]
    public async Task The_groups_of_the_tenant_are_answered_with_the_page_that_was_asked_for()
    {
        // The route that reads the groups is one of the administration: the role opens
        // the door and the permission of the deny-overrides says which door.
        using var client = _factory.CreateAuthenticatedClient(roles: ["Administrator"]);

        await ApiTestData.GrantPermissionAsync("Workflow.Admin.Manage");

        var response = await client.GetAsync("/api/v1/users-groups/groups?pageSize=7");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        Assert.Equal(1, body.GetProperty("pageNumber").GetInt32());
        Assert.Equal(7, body.GetProperty("pageSize").GetInt32());
    }

    [PostgresFact]
    public async Task The_queue_of_the_phone_is_answered_with_the_page_that_was_asked_for()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide");

        var response = await client.GetAsync("/api/v1/mobile/approvals?pageSize=9");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(
            await response.Content.ReadAsStringAsync(),
            SerializerOptions);

        Assert.Equal(9, body.GetProperty("pageSize").GetInt32());
        Assert.Equal(0, body.GetProperty("totalCount").GetInt32());
    }
}
