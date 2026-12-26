using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The definitions of the custom workflows (§2.1): the draft, the activities of the
/// catalogue, the four eyes of the publication and the hash of the content.
/// </summary>
public class CustomWorkflowDefinitionApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public CustomWorkflowDefinitionApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_draft_carries_its_activities_its_state_and_its_hash()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[]
            {
                new { type = "FlowDecision", name = "the branch" },
                new { type = "Timer", name = "the wait" },
            },
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal("draft", body.GetProperty("status").GetString());
        Assert.Equal(64, body.GetProperty("content_sha256").GetString()!.Length);
        Assert.Equal(
            new[] { "the branch", "the wait" },
            body.GetProperty("activities").EnumerateArray().Select(activity => activity.GetString()));
    }

    [PostgresFact]
    public async Task An_activity_the_catalogue_forbids_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[]
            {
                new { type = "HttpRequest", name = "the call" },
            },
        });

        // The payload was read and the definition was refused: the refusal is a 422.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_author_may_not_approve_his_own_definition()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        // The author holds the approval as well: the refusal is then the one of the two
        // eyes and not the one of a permission that is missing.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Approve");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var id = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync())
            .GetProperty("id").GetString();

        // The author submits the draft for approval.
        var submitted = await client.PostAsync($"/api/v1/workflow-definitions/{id}/publish", null);

        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await submitted.Content.ReadAsStringAsync());
        Assert.Equal("pending_approval", body.GetProperty("status").GetString());

        // The author may not approve it: the publication has two eyes.
        var approved = await client.PostAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}/publish",
            new { decision = "approved" });

        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
    }

    [PostgresFact]
    public async Task A_draft_that_carries_a_description_or_a_service_level_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        // The envelope of §2.1 holds the activities, the author and the hash. A
        // description and a service level are dropped by the draft, and a field that is
        // dropped without a word is a field the caller believes it wrote.
        var withDescription = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            description = "A description of the custom workflow.",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, withDescription.StatusCode);

        var withServiceLevel = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            serviceLevelMinutes = 30,
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, withServiceLevel.StatusCode);
    }

    [PostgresFact]
    public async Task Only_the_author_may_submit_the_draft_for_the_approval()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var id = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync())
            .GetProperty("id").GetString();

        // Somebody else submits the draft of the author, and could approve it himself:
        // the publication would have one eye and not two.
        using var other = _factory.CreateAuthenticatedClient("user-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write", "tenant-1", "user-2");

        var submitted = await other.PostAsync($"/api/v1/workflow-definitions/{id}/publish", null);

        Assert.Equal(HttpStatusCode.Conflict, submitted.StatusCode);

        // The draft is still a draft.
        var read = await client.GetAsync($"/api/v1/workflow-definitions/{id}");

        var body = JsonSerializer.Deserialize<JsonElement>(await read.Content.ReadAsStringAsync());

        Assert.Equal("draft", body.GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task Another_caller_may_approve_the_definition_and_it_is_published()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var id = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync())
            .GetProperty("id").GetString();

        await client.PostAsync($"/api/v1/workflow-definitions/{id}/publish", null);

        // The approver is somebody else, and the approval is a permission of its own.
        using var approver = _factory.CreateAuthenticatedClient(userId: "user-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Approve", userId: "user-2");

        var approved = await approver.PostAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}/publish",
            new { decision = "approved" });

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await approved.Content.ReadAsStringAsync());

        Assert.Equal("active", body.GetProperty("status").GetString());
        Assert.Equal("user-2", body.GetProperty("approved_by").GetString());
    }

    [PostgresFact]
    public async Task A_published_definition_may_not_be_written()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var id = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync())
            .GetProperty("id").GetString();

        await client.PostAsync($"/api/v1/workflow-definitions/{id}/publish", null);

        using var approver = _factory.CreateAuthenticatedClient(userId: "user-2");

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Approve", userId: "user-2");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write", userId: "user-2");

        await approver.PostAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}/publish",
            new { decision = "approved" });

        // The definition is published, and a published definition is immutable.
        var edited = await approver.PatchAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}",
            new { activities = new[] { new { type = "Timer", name = "another wait" } } });

        Assert.Equal(HttpStatusCode.Conflict, edited.StatusCode);
    }

    [PostgresFact]
    public async Task An_activity_that_carries_an_expression_that_may_not_run_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[]
            {
                new { type = "FlowDecision", name = "the branch", expression = "File.ReadAllText(\"/etc/passwd\")" },
            },
        });

        // The activity is one the catalogue holds, and the expression it carries is not
        // one the engine may read: the definition is refused.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_change_that_names_no_activity_keeps_the_activities_of_the_draft()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();

        // The change names the name and no activity.
        var edited = await client.PatchAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}",
            new { name = "The custom workflow, revised" });

        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);

        var after = JsonSerializer.Deserialize<JsonElement>(await edited.Content.ReadAsStringAsync());

        Assert.Equal("The custom workflow, revised", after.GetProperty("name").GetString());
        Assert.Equal(
            new[] { "the wait" },
            after.GetProperty("activities").EnumerateArray().Select(activity => activity.GetString()));
    }

    [PostgresFact]
    public async Task An_activity_that_carries_no_name_is_refused_as_a_payload_that_cannot_be_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "" } },
        });

        // The payload was read and could not be: the refusal is a 400 and not a failure
        // of the service.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_write_that_edits_a_draft_that_moved_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();
        var hash = body.GetProperty("content_sha256").GetString();

        // Somebody else changed the draft in the meantime.
        var moved = await client.PatchAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}",
            new { activities = new[] { new { type = "Timer", name = "another wait" } } });

        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        // The caller holds the hash of the content it read, and the content moved.
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"/api/v1/workflow-definitions/{id}")
        {
            Content = JsonContent.Create(new
            {
                activities = new[] { new { type = "Timer", name = "a third wait" } },
            }),
        };

        request.Headers.TryAddWithoutValidation("If-Match", $"\"{hash}\"");

        var stale = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
    }

    [PostgresFact]
    public async Task A_caller_that_may_write_a_draft_may_not_approve_it()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var id = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync())
            .GetProperty("id").GetString();

        await client.PostAsync($"/api/v1/workflow-definitions/{id}/publish", null);

        // The approval is a permission of its own: a caller that may write a draft may
        // not approve one.
        var approved = await client.PostAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}/publish",
            new { decision = "approved" });

        Assert.Equal(HttpStatusCode.Forbidden, approved.StatusCode);
    }

    [PostgresFact]
    public async Task A_change_that_empties_the_activities_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var id = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync())
            .GetProperty("id").GetString();

        // A definition without an activity is not a definition, and a list that is
        // emptied by mistake is refused and not read as "no change".
        var edited = await client.PatchAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}",
            new { activities = Array.Empty<object>() });

        Assert.Equal(HttpStatusCode.BadRequest, edited.StatusCode);
    }

    [PostgresFact]
    public async Task The_route_of_the_versions_of_the_engine_may_not_publish_a_draft()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();
        var key = body.GetProperty("key").GetString();

        // The route of the versions of the engine publishes a definition without the
        // four eyes, and it may not publish a draft behind their back.
        var published = await client.PutAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key,
            name = "The custom workflow, published behind their back",
            definitionPayload = "{\"activities\":[]}",
        });

        Assert.Equal(HttpStatusCode.Conflict, published.StatusCode);
    }

    [PostgresFact]
    public async Task The_answer_carries_the_hash_of_the_content_in_the_header_of_the_precondition()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var body = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
        var id = body.GetProperty("id").GetString();
        var hash = body.GetProperty("content_sha256").GetString();

        // The precondition of the next write travels in the header, and the header
        // carries the hash of the content.
        Assert.Equal($"\"{hash}\"", created.Headers.GetValues("ETag").Single());

        var read = await client.GetAsync($"/api/v1/workflow-definitions/{id}");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal($"\"{hash}\"", read.Headers.GetValues("ETag").Single());
    }

    [PostgresFact]
    public async Task The_answer_carries_the_facts_of_the_publication()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Approve");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var createdBody = await created.Content.ReadAsStringAsync();
        var body = JsonSerializer.Deserialize<JsonElement>(createdBody);
        var id = body.GetProperty("id").GetString();

        // The author of the draft is named, and the moment of the submission is carried.
        Assert.Equal("user-1", body.GetProperty("author").GetString());

        var submit = await client.PostAsync($"/api/v1/workflow-definitions/{id}/publish", null);

        var submitted = JsonSerializer.Deserialize<JsonElement>(await submit.Content.ReadAsStringAsync());

        // The moment of the submission is carried, and the state of the draft says that
        // it waits for the approval.
        Assert.NotNull(submitted.GetProperty("submitted_at_utc").GetString());
        Assert.Equal("pending_approval", submitted.GetProperty("status").GetString());

        // A refused draft keeps the reason of the refusal: it is the one thing the
        // author has to read.
        var refused = await client.PostAsJsonAsync(
            $"/api/v1/workflow-definitions/{id}/publish",
            new { decision = "refused", reason = "The wait is too long." });

        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);

        var after = JsonSerializer.Deserialize<JsonElement>(await refused.Content.ReadAsStringAsync());

        Assert.Equal("The wait is too long.", after.GetProperty("refusal_reason").GetString());
        Assert.Equal("draft", after.GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task The_list_reads_the_names_of_the_page_the_platform_used_before_as_well()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.GetAsync("/api/v1/workflow-definitions?pageNumber=1&pageSize=25");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal(1, body.GetProperty("page_number").GetInt32());
        Assert.Equal(25, body.GetProperty("page_size").GetInt32());
    }

    [PostgresFact]
    public async Task A_list_that_carries_nothing_where_an_activity_should_be_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new object?[] { null },
        });

        // The payload could not be read, and a failure of the service is not the answer.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task One_definition_is_read_by_its_id()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var created = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        var id = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync())
            .GetProperty("id").GetString();

        var read = await client.GetAsync($"/api/v1/workflow-definitions/{id}");

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var body = JsonSerializer.Deserialize<JsonElement>(await read.Content.ReadAsStringAsync());

        Assert.Equal(id, body.GetProperty("id").GetString());
        Assert.Equal("The custom workflow", body.GetProperty("name").GetString());
    }

    [PostgresFact]
    public async Task A_definition_that_carries_the_activities_and_the_payload_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        // A definition of the engine and a draft of a custom workflow are two kinds of
        // definition, and a request that carries both is refused: the platform does not
        // choose for the caller.
        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            definitionPayload = "{\"v\":1}",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_draft_that_carries_a_key_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = "the-key",
            name = "The custom workflow",
            activities = new[] { new { type = "Timer", name = "the wait" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_refusal_of_an_activity_names_the_place_it_stands_at()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        var response = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            name = "The custom workflow",
            activities = new[]
            {
                new { type = "FlowDecision", name = "the branch" },
                new { type = "HttpRequest", name = "the call" },
            },
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        // The refusal names the place the activity stands at: a definition of ten
        // activities is read by the operator, and a refusal that names no place sends
        // him looking for the activity that was the problem.
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Contains(
            body.GetProperty("details").EnumerateArray(),
            detail => detail.GetProperty("field").GetString() == "activities[1]");
    }

    [PostgresFact]
    public async Task A_page_that_cannot_be_read_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");

        // A caller that asks for a page of "abc" gets a refusal and not the page of
        // fifty the platform would answer with.
        var response = await client.GetAsync("/api/v1/workflow-definitions?page_number=abc");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

}
