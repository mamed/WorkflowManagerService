using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The queues of the tasks of the CMS and the stages of their approvals: the claim, the
/// release, the completion and the decision.
/// </summary>
/// <remarks>
/// These are routes of the CMS, and their wire shape is the one of the CMS: the names of
/// the payload are <c>snake_case</c> and the page carries the envelope of the platform.
/// </remarks>
public class TaskEndpointTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public TaskEndpointTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_queue_of_the_officer_is_read_and_the_task_is_claimed()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var taskId = GivenTask(assigneeUserId: null);

        var response = await client.GetAsync("/api/v1/tasks");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        // The page carries the envelope of the platform.
        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.False(page.GetProperty("has_more").GetBoolean());

        var task = page.GetProperty("items")[0];

        Assert.Equal(taskId, task.GetProperty("id").GetGuid());
        Assert.Equal("open", task.GetProperty("status").GetString());
        Assert.Equal("on_track", task.GetProperty("sla_state").GetString());
        Assert.Equal("Normal", task.GetProperty("classification").GetString());

        var claim = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tasks/{taskId}/claim");
        claim.Headers.Add("Idempotency-Key", "a-key-of-the-claim");

        var claimed = await client.SendAsync(claim);
        var claimedBody = await claimed.Content.ReadAsStringAsync();

        Assert.True(
            claimed.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)claimed.StatusCode}: {claimedBody}");

        var claimedTask = JsonSerializer.Deserialize<JsonElement>(claimedBody);

        Assert.Equal("claimed", claimedTask.GetProperty("status").GetString());
        Assert.Equal("user-1", claimedTask.GetProperty("assignee_user_id").GetString());
    }

    [PostgresFact]
    public async Task The_claim_of_a_task_another_officer_holds_is_refused_with_its_own_code()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var taskId = GivenTask(assigneeUserId: "user-2");

        var claim = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tasks/{taskId}/claim");
        claim.Headers.Add("Idempotency-Key", "a-key-of-the-claim");

        var response = await client.SendAsync(claim);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("TaskAlreadyClaimed", body, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task A_write_without_the_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var taskId = GivenTask(assigneeUserId: null);

        var response = await client.PostAsync($"/api/v1/tasks/{taskId}/claim", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_task_is_released_and_completed()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var taskId = GivenTask(assigneeUserId: "user-1");

        var release = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tasks/{taskId}/release");
        release.Headers.Add("Idempotency-Key", "a-key-of-the-release");

        var released = await client.SendAsync(release);
        var releasedBody = await released.Content.ReadAsStringAsync();

        Assert.True(
            released.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)released.StatusCode}: {releasedBody}");

        Assert.Equal(
            "open",
            JsonSerializer.Deserialize<JsonElement>(releasedBody).GetProperty("status").GetString());

        var claim = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tasks/{taskId}/claim");
        claim.Headers.Add("Idempotency-Key", "a-key-of-the-claim");

        await client.SendAsync(claim);

        var complete = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tasks/{taskId}/complete");
        complete.Headers.Add("Idempotency-Key", "a-key-of-the-completion");

        var completed = await client.SendAsync(complete);
        var completedBody = await completed.Content.ReadAsStringAsync();

        Assert.True(
            completed.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)completed.StatusCode}: {completedBody}");

        Assert.Equal(
            "completed",
            JsonSerializer.Deserialize<JsonElement>(completedBody).GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task The_completion_of_a_task_that_waits_for_its_approval_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var taskId = GivenTask(assigneeUserId: "user-1");
        GivenStage(taskId, approverUserId: "user-1", stageNo: 1);

        var complete = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tasks/{taskId}/complete");
        complete.Headers.Add("Idempotency-Key", "a-key-of-the-completion");

        var response = await client.SendAsync(complete);
        var body = await response.Content.ReadAsStringAsync();

        // The work of the task is not over while the approval of it is not given.
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("TaskAwaitingApproval", body, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task The_queue_of_the_approvals_is_read_and_the_stage_is_decided()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var taskId = GivenTask(assigneeUserId: "user-1");
        var approvalId = GivenStage(taskId, approverUserId: "user-1", stageNo: 1);

        var response = await client.GetAsync("/api/v1/approval-steps");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());

        var approval = page.GetProperty("items")[0];

        Assert.Equal(approvalId, approval.GetProperty("id").GetGuid());
        Assert.Equal(taskId, approval.GetProperty("task_id").GetGuid());
        Assert.Equal("pending", approval.GetProperty("decision").GetString());
        Assert.Equal("sequential", approval.GetProperty("mode").GetString());

        var decide = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/approval-steps/{approvalId}/decide")
        {
            Content = JsonContent.Create(new { decision = "approved" }),
        };

        decide.Headers.Add("Idempotency-Key", "a-key-of-the-decision");

        var decided = await client.SendAsync(decide);
        var decidedBody = await decided.Content.ReadAsStringAsync();

        Assert.True(
            decided.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)decided.StatusCode}: {decidedBody}");

        var stage = JsonSerializer.Deserialize<JsonElement>(decidedBody);

        Assert.Equal("approved", stage.GetProperty("decision").GetString());
        Assert.Equal("user-1", stage.GetProperty("decided_by").GetString());
    }

    [PostgresFact]
    public async Task The_decision_of_a_stage_that_is_not_open_is_refused_with_the_code_of_the_quorum()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync("user-1");

        var taskId = GivenTask(assigneeUserId: "user-1");
        GivenStage(taskId, approverUserId: "user-1", stageNo: 1);
        var second = GivenStage(taskId, approverUserId: "user-1", stageNo: 2);

        var decide = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/approval-steps/{second}/decide")
        {
            Content = JsonContent.Create(new { decision = "approved" }),
        };

        decide.Headers.Add("Idempotency-Key", "a-key-of-the-decision");

        var response = await client.SendAsync(decide);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("ApprovalQuorumNotMet", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// Grants the permissions of the tasks and of the approvals to an officer of the test.
    /// </summary>
    private static async Task GrantAsync(string userId)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Task.Read", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Task.Claim", userId: userId);
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide", userId: userId);
    }

    /// <summary>
    /// Raises a task in the store of the platform and answers with its identity.
    /// </summary>
    private Guid GivenTask(string? assigneeUserId)
    {
        var taskId = Guid.NewGuid();

        _factory.Execute(
            """
            INSERT INTO workflow_mgr.cms_tasks
                ("Id", "TenantId", "Title", "Status", "Classification", "CreatedBy", "CreatedAtUtc", "UpdatedAtUtc", "RowVersion")
            VALUES
                (@id, @tenant, 'Read the item and answer it', 'open', 'Normal', 'user-1', now(), now(), 0);
            """,
            ("id", taskId),
            ("tenant", ApiFactory.TenantId));

        if (assigneeUserId is not null)
        {
            _factory.Execute(
                """
                UPDATE workflow_mgr.cms_tasks
                SET "AssigneeUserId" = @assignee, "Status" = 'claimed'
                WHERE "Id" = @id;
                """,
                ("id", taskId),
                ("assignee", assigneeUserId));
        }

        return taskId;
    }

    /// <summary>
    /// Raises a stage of an approval in the store of the platform and answers with its
    /// identity.
    /// </summary>
    private Guid GivenStage(Guid taskId, string approverUserId, int stageNo)
    {
        var approvalId = Guid.NewGuid();

        _factory.Execute(
            """
            INSERT INTO workflow_mgr.approval_steps
                ("Id", "TenantId", "TaskId", "StageNo", "Mode", "RequiredCount", "ApproverUserId", "Decision",
                 "Classification", "CreatedBy", "CreatedAtUtc", "UpdatedAtUtc", "RowVersion")
            VALUES
                (@id, @tenant, @task, @stage, 'sequential', 1, @approver, 'pending',
                 'Normal', 'user-1', now(), now(), 0);
            """,
            ("id", approvalId),
            ("tenant", ApiFactory.TenantId),
            ("task", taskId),
            ("stage", stageNo),
            ("approver", approverUserId));

        return approvalId;
    }
}
