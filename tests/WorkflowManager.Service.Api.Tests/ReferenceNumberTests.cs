using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The reference number of a correspondence, as the CMS asks for it: the number is
/// allocated once, on submit, and a submit that is retried cannot burn a second one.
/// </summary>
/// <remarks>
/// This is a route of the CMS, and its wire shape is the one of the CMS: the names of the
/// payload are <c>snake_case</c>.
/// </remarks>
public class ReferenceNumberTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly Guid Correspondence = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private static readonly Guid Placeholder = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private readonly ApiFactory _factory;

    public ReferenceNumberTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_number_is_allocated_through_the_api()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.ReferenceNumber.Allocate");

        var response = await AllocateAsync(client, Correspondence, Placeholder, key: "a-key-of-the-write");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var allocation = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(Correspondence, allocation.GetProperty("correspondence_id").GetGuid());
        Assert.Equal(Placeholder, allocation.GetProperty("draft_placeholder").GetGuid());
        Assert.Equal("DGS/000001", allocation.GetProperty("ref_number").GetString());
        Assert.Equal("correspondence", allocation.GetProperty("sequence_name").GetString());
        Assert.True(allocation.GetProperty("allocated_at_utc").GetDateTimeOffset() > DateTimeOffset.MinValue);
    }

    [PostgresFact]
    public async Task The_same_placeholder_yields_the_same_number()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.ReferenceNumber.Allocate");

        var first = await AllocateAsync(client, Correspondence, Placeholder, key: "a-key-of-the-write");
        var second = await AllocateAsync(client, Correspondence, Placeholder, key: "another-key");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        var firstBody = JsonSerializer.Deserialize<JsonElement>(await first.Content.ReadAsStringAsync());
        var secondBody = JsonSerializer.Deserialize<JsonElement>(await second.Content.ReadAsStringAsync());

        Assert.Equal(
            firstBody.GetProperty("ref_number").GetString(),
            secondBody.GetProperty("ref_number").GetString());
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.ReferenceNumber.Allocate");

        var response = await AllocateAsync(client, Correspondence, Placeholder, key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // The refusal happens before anything is written: the sequence of the tenant has
        // not moved.
        var sequences = _factory.Query(
            """SELECT "NextValue" FROM workflow_mgr.ref_number_sequences WHERE "TenantId" = 'tenant-1';""");

        Assert.Empty(sequences);
    }

    [PostgresFact]
    public async Task A_retried_request_answers_with_the_identical_number()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.ReferenceNumber.Allocate");

        // The request is retried: the same tenant and the same key of the write. The
        // request-level deduplication of the platform answers with the allocation that was
        // made the first time, and no second number of the sequence is burned.
        var first = await AllocateAsync(client, Correspondence, Placeholder, key: "the-key-of-the-write");
        var retry = await AllocateAsync(client, Correspondence, Placeholder, key: "the-key-of-the-write");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);

        var firstBody = JsonSerializer.Deserialize<JsonElement>(await first.Content.ReadAsStringAsync());
        var retryBody = JsonSerializer.Deserialize<JsonElement>(await retry.Content.ReadAsStringAsync());

        // The AC of P1-T8: the retried allocate returns the identical DGS reference.
        Assert.Equal(
            firstBody.GetProperty("ref_number").GetString(),
            retryBody.GetProperty("ref_number").GetString());

        // The retry is a replay of the allocation that was made: the moment of the
        // allocation is the one of the first request, not a new one.
        Assert.Equal(
            firstBody.GetProperty("allocated_at_utc").GetDateTimeOffset(),
            retryBody.GetProperty("allocated_at_utc").GetDateTimeOffset());

        // The sequence moved once: the retry burned no second number.
        var sequences = _factory.Query(
            """SELECT "NextValue" FROM workflow_mgr.ref_number_sequences WHERE "TenantId" = 'tenant-1';""");

        Assert.Single(sequences);
        Assert.Equal(1L, Convert.ToInt64(sequences[0]["NextValue"]));
    }

    [PostgresFact]
    public async Task A_placeholder_of_another_correspondence_is_a_conflict()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.ReferenceNumber.Allocate");

        await AllocateAsync(client, Correspondence, Placeholder, key: "a-key-of-the-write");

        var response = await AllocateAsync(
            client,
            Guid.Parse("88888888-8888-8888-8888-888888888888"),
            Placeholder,
            key: "another-key");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_allocate_a_number()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller may read the definitions of the tenant, but the reference numbers of
        // the correspondences are not for everybody.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await AllocateAsync(client, Correspondence, Placeholder, key: "a-key-of-the-write");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>Asks the service for the reference number of a correspondence.</summary>
    private static Task<HttpResponseMessage> AllocateAsync(
        HttpClient client,
        Guid correspondenceId,
        Guid placeholder,
        string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ref-numbers:allocate")
        {
            Content = JsonContent.Create(new
            {
                correspondence_id = correspondenceId,
                draft_placeholder = placeholder,
            }),
        };

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return client.SendAsync(request);
    }
}
