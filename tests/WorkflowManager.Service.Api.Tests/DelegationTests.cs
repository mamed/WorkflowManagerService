using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The delegations of the officers of the CMS: the delegation itself, the tab of the
/// delegate, and the routing the delegate makes in the name of the officer who delegated
/// to him.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c>.
/// </remarks>
public class DelegationTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public DelegationTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_delegation_is_created_and_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client, "user-2");
        var body = await created.Content.ReadAsStringAsync();

        Assert.True(
            created.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)created.StatusCode}: {body}");

        var delegation = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("user-1", delegation.GetProperty("delegator_user_id").GetString());
        Assert.Equal("user-2", delegation.GetProperty("delegate_user_id").GetString());
        Assert.True(delegation.GetProperty("active").GetBoolean());

        var response = await client.GetAsync($"/api/v1/delegations/{delegation.GetProperty("id").GetGuid()}");
        var read = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {read}");

        var readBack = JsonSerializer.Deserialize<JsonElement>(read);

        Assert.Equal("user-2", readBack.GetProperty("delegate_user_id").GetString());
        Assert.True(readBack.GetProperty("active").GetBoolean());
    }

    [PostgresFact]
    public async Task The_delegations_are_read_in_both_directions()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        await CreateAsync(client, "user-2");

        var response = await client.GetAsync("/api/v1/delegations");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal("user-2", page.GetProperty("items")[0].GetProperty("delegate_user_id").GetString());
    }

    [PostgresFact]
    public async Task The_revocation_is_immediate()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client, "user-2");
        var delegationId = JsonSerializer.Deserialize<JsonElement>(
            await created.Content.ReadAsStringAsync()).GetProperty("id").GetGuid();

        var revoked = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/delegations/{delegationId}");

        revoked.Headers.Add("Idempotency-Key", "a-key-of-the-revocation");

        var revokedResponse = await client.SendAsync(revoked);

        Assert.Equal(HttpStatusCode.NoContent, revokedResponse.StatusCode);

        var response = await client.GetAsync($"/api/v1/delegations/{delegationId}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var readBack = JsonSerializer.Deserialize<JsonElement>(body);

        // The delegation is not evaluated any more, and the answer says why.
        Assert.False(readBack.GetProperty("active").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(readBack.GetProperty("refusal_reason").GetString()));
    }

    [PostgresFact]
    public async Task A_write_without_the_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/delegations")
        {
            Content = JsonContent.Create(new
            {
                delegate_user_id = "user-2",
                starts_at_utc = DateTimeOffset.UtcNow.AddMinutes(-5).ToString("O"),
                ends_at_utc = DateTimeOffset.UtcNow.AddHours(5).ToString("O"),
            }),
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_delegation_to_himself_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var created = await CreateAsync(client, "user-1");
        var body = await created.Content.ReadAsStringAsync();

        // The payload was fine, and it is a rule of the delegation that forbids it.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, created.StatusCode);
        Assert.Contains("himself", body, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task The_delegate_sees_the_box_of_the_delegating_user()
    {
        using var delegator = _factory.CreateAuthenticatedClient("user-1");
        using var delegateClient = _factory.CreateAuthenticatedClient("user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var itemId = await GivenAsync(delegator);

        var created = await CreateAsync(delegator, "user-2");
        var delegationId = JsonSerializer.Deserialize<JsonElement>(
            await created.Content.ReadAsStringAsync()).GetProperty("id").GetGuid();

        var response = await delegateClient.GetAsync($"/api/v1/delegations/{delegationId}/box?box=inbox");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        // The tab is the box of the delegating user, and the answer says that the caller
        // is looking at a delegated tab.
        Assert.True(page.GetProperty("is_delegated_view").GetBoolean());
        Assert.Equal("user-1", page.GetProperty("delegator_user_id").GetString());
        Assert.Equal(itemId, page.GetProperty("items")[0].GetProperty("id").GetGuid());
    }

    [PostgresFact]
    public async Task The_delegate_routes_the_item_of_the_delegating_user()
    {
        using var delegator = _factory.CreateAuthenticatedClient("user-1");
        using var delegateClient = _factory.CreateAuthenticatedClient("user-2");

        await GrantAsync("user-1");
        await GrantAsync("user-2");

        var itemId = await GivenAsync(delegator);

        var created = await CreateAsync(delegator, "user-2");
        var delegationId = JsonSerializer.Deserialize<JsonElement>(
            await created.Content.ReadAsStringAsync()).GetProperty("id").GetGuid();

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/delegations/{delegationId}/correspondences/{itemId}/transfers")
        {
            Content = JsonContent.Create(new
            {
                kind = "send",
                to_user_id = "user-3",
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-transfer");

        var response = await delegateClient.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var transfer = JsonSerializer.Deserialize<JsonElement>(body);

        // The item moves in the name of the delegating user.
        Assert.Equal("user-1", transfer.GetProperty("from_user_id").GetString());
        Assert.Equal("user-3", transfer.GetProperty("to_user_id").GetString());
    }

    /// <summary>
    /// Grants the permissions of the delegations to an officer of the test.
    /// </summary>
    private static async Task GrantAsync(string userId)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Delegation.Manage", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Delegation.Read", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Transfer", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Submit", userId: userId);
    }

    /// <summary>
    /// Creates an item in the box of the officer and answers with its identity.
    /// </summary>
    private static async Task<Guid> GivenAsync(HttpClient client)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "incoming",
                subject = "the subject of the item",
                body = "the body of the item",
                classification = "Normal",
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var correspondenceId = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();

        // The item is submitted, so it may be routed and read in the inbox.
        var submit = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/submit");

        submit.Headers.Add("Idempotency-Key", "a-key-of-the-submit");

        var submitted = await client.SendAsync(submit);
        var submittedBody = await submitted.Content.ReadAsStringAsync();

        Assert.True(
            submitted.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)submitted.StatusCode}: {submittedBody}");

        return correspondenceId;
    }

    /// <summary>Creates a delegation of the caller.</summary>
    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, string delegateUserId)
    {
        var now = DateTimeOffset.UtcNow;

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/delegations")
        {
            Content = JsonContent.Create(new
            {
                delegate_user_id = delegateUserId,
                starts_at_utc = now.AddMinutes(-5).ToString("O"),
                ends_at_utc = now.AddHours(5).ToString("O"),
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        return client.SendAsync(request);
    }
}
