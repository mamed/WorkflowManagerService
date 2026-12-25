using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The jobs of the OCR of the CMS: the row that survives the service of the OCR, the
/// pages it read, the index of their text, and the sweep that closes the jobs that are
/// stalled.
/// </summary>
public class OcrJobTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public OcrJobTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_job_is_opened_and_the_row_is_written()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var response = await OpenAsync(client, correspondenceId, attachmentId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var job = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal("queued", job.GetProperty("status").GetString());
        Assert.Equal(correspondenceId, job.GetProperty("correspondence_id").GetGuid());
        Assert.Equal(attachmentId, job.GetProperty("attachment_id").GetGuid());
        Assert.False(job.GetProperty("quality_ok").GetBoolean());

        // The row of the job is there.
        var rows = _factory.Query("""SELECT "Status" FROM workflow_mgr.ocr_jobs;""");

        Assert.Single(rows);
        Assert.Equal("queued", rows[0]["Status"]);
    }

    [PostgresFact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var response = await OpenAsync(client, correspondenceId, attachmentId, key: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // The refusal happens before anything is written.
        var rows = _factory.Query("""SELECT "Id" FROM workflow_mgr.ocr_jobs;""");

        Assert.Empty(rows);
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_open_a_job()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach");

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var response = await OpenAsync(client, correspondenceId, attachmentId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_pages_are_stored_and_the_mean_confidence_answers()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var jobId = await OpenJobAsync(client, correspondenceId, attachmentId);

        var response = await PutPagesAsync(client, jobId, 0.90, 0.80);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var result = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(2, result.GetProperty("pages_stored").GetInt32());
        Assert.Equal(0.85, result.GetProperty("mean_confidence").GetDouble(), 3);

        // The pages are in their own table, and the job knows how far it got.
        var pages = _factory.Query("""SELECT "PageNo" FROM workflow_mgr.ocr_pages ORDER BY "PageNo";""");

        Assert.Equal(2, pages.Count);

        var rows = _factory.Query("""SELECT "PagesDone", "QualityOk" FROM workflow_mgr.ocr_jobs;""");

        Assert.Equal(2, rows[0]["PagesDone"]);
        Assert.Equal(true, rows[0]["QualityOk"]);
    }

    [PostgresFact]
    public async Task A_job_below_the_gate_of_the_quality_is_completed_with_no_code_of_failure()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var jobId = await OpenJobAsync(client, correspondenceId, attachmentId);

        await PutPagesAsync(client, jobId, 0.40);

        var response = await PatchAsync(client, jobId, new { status = "completed" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var job = JsonSerializer.Deserialize<JsonElement>(body);

        // A readable page with a low confidence is a result and not a failure.
        Assert.Equal("completed", job.GetProperty("status").GetString());
        Assert.False(job.GetProperty("quality_ok").GetBoolean());
        Assert.Equal(JsonValueKind.Null, job.GetProperty("error_code").ValueKind);
    }

    [PostgresFact]
    public async Task The_pages_of_a_job_are_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var jobId = await OpenJobAsync(client, correspondenceId, attachmentId);

        await PutPagesAsync(client, jobId, 0.90, 0.80);

        var response = await client.GetAsync($"/api/v1/ocr-jobs/{jobId}/pages");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var pages = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(2, pages.GetArrayLength());
        Assert.Equal(1, pages[0].GetProperty("page_no").GetInt32());
        Assert.Equal("the text of the page 1", pages[0].GetProperty("text").GetString());
        Assert.Equal("Normal", pages[0].GetProperty("classification").GetString());
    }

    [PostgresFact]
    public async Task A_job_that_is_over_stays_over()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var jobId = await OpenJobAsync(client, correspondenceId, attachmentId);

        await PatchAsync(client, jobId, new { status = "completed" });

        var response = await PatchAsync(client, jobId, new { status = "failed", error_code = "TIMEOUT" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        var rows = _factory.Query("""SELECT "Status", "ErrorCode" FROM workflow_mgr.ocr_jobs;""");

        Assert.Equal("completed", rows[0]["Status"]);
        Assert.Null(rows[0]["ErrorCode"]);
    }

    [PostgresFact]
    public async Task The_sweep_closes_the_jobs_that_are_stalled()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.OcrSweep");

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var jobId = await OpenJobAsync(client, correspondenceId, attachmentId);

        // The job waited for six minutes: it is stalled.
        _factory.Execute(
            """
            UPDATE workflow_mgr.ocr_jobs
            SET "UpdatedAtUtc" = now() - interval '6 minutes'
            WHERE "Id" = @id;
            """,
            ("@id", jobId));

        var response = await client.PostAsync("/api/v1/ocr-jobs:sweep", null);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        Assert.Equal(1, JsonSerializer.Deserialize<JsonElement>(body).GetProperty("closed_count").GetInt32());

        var rows = _factory.Query("""SELECT "Status", "ErrorCode" FROM workflow_mgr.ocr_jobs;""");

        Assert.Equal("failed", rows[0]["Status"]);
        Assert.Equal("OCR_UNAVAILABLE", rows[0]["ErrorCode"]);
    }

    [PostgresFact]
    public async Task The_index_holds_the_clean_text_and_refuses_the_rows_of_a_restricted_page()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantAsync();

        var (correspondenceId, attachmentId) = await ItemWithAttachmentAsync(client);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ocr-index")
        {
            Content = JsonContent.Create(new
            {
                entries = new[]
                {
                    new
                    {
                        correspondence_id = correspondenceId,
                        attachment_id = attachmentId,
                        page_no = 1,
                        text = "the clean text of the page",
                        classification = "Normal",
                    },
                    new
                    {
                        correspondence_id = correspondenceId,
                        attachment_id = attachmentId,
                        page_no = 2,
                        text = "the text of a restricted page",
                        classification = "Restricted",
                    },
                },
            }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var result = JsonSerializer.Deserialize<JsonElement>(body);

        Assert.Equal(1, result.GetProperty("indexed_count").GetInt32());
        Assert.Equal(1, result.GetProperty("skipped_count").GetInt32());

        // The row of the shared index is there, with its searchable vector.
        var rows = _factory.Query(
            """SELECT "PageNo", "Classification", "Tsv"::text AS "Tsv" FROM workflow_mgr.ocr_search_index;""");

        Assert.Single(rows);
        Assert.Equal(1, rows[0]["PageNo"]);
        Assert.Equal("Normal", rows[0]["Classification"]);
        Assert.Contains("clean", (string)rows[0]["Tsv"]!);
    }

    /// <summary>Grants the permissions of the OCR to the caller of the test.</summary>
    private static async Task GrantAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Ocr");
    }

    /// <summary>Creates an item of the test with an attachment, and answers with their identities.</summary>
    private static async Task<(Guid CorrespondenceId, Guid AttachmentId)> ItemWithAttachmentAsync(HttpClient client)
    {
        var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "incoming",
                subject = "the subject of the item",
                body = "the body of the item",
                classification = "Normal",
            }),
        };

        create.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var created = await client.SendAsync(create);
        var createdBody = await created.Content.ReadAsStringAsync();

        Assert.True(
            created.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)created.StatusCode}: {createdBody}");

        var correspondenceId = JsonSerializer.Deserialize<JsonElement>(createdBody).GetProperty("id").GetGuid();

        var attach = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/correspondences/{correspondenceId}/attachments")
        {
            Content = JsonContent.Create(new
            {
                kind = "scan",
                file_name = "the-scan.pdf",
                content_type = "application/pdf",
                size_bytes = 1024,
                sha256 = new string('a', 64),
                classification = "Normal",
                storage_key = "av-clean/normal/the-scan.pdf",
            }),
        };

        attach.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        var attached = await client.SendAsync(attach);
        var attachedBody = await attached.Content.ReadAsStringAsync();

        Assert.True(
            attached.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)attached.StatusCode}: {attachedBody}");

        var attachmentId = JsonSerializer.Deserialize<JsonElement>(attachedBody).GetProperty("id").GetGuid();

        return (correspondenceId, attachmentId);
    }

    /// <summary>Opens a job of the OCR.</summary>
    private static async Task<HttpResponseMessage> OpenAsync(
        HttpClient client,
        Guid correspondenceId,
        Guid attachmentId,
        string? key = "a-key-of-the-write")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ocr-jobs")
        {
            Content = JsonContent.Create(new
            {
                correspondence_id = correspondenceId,
                attachment_id = attachmentId,
            }),
        };

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }

    /// <summary>Opens a job of the OCR and answers with its identity.</summary>
    private static async Task<Guid> OpenJobAsync(
        HttpClient client,
        Guid correspondenceId,
        Guid attachmentId)
    {
        var response = await OpenAsync(client, correspondenceId, attachmentId);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>Stores the pages of a job.</summary>
    private static async Task<HttpResponseMessage> PutPagesAsync(
        HttpClient client,
        Guid jobId,
        params double[] confidences)
    {
        var pages = confidences
            .Select((confidence, index) => new
            {
                page_no = index + 1,
                text = $"the text of the page {index + 1}",
                confidence,
                language = "ara",
                classification = "Normal",
            })
            .ToArray();

        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/ocr-jobs/{jobId}/pages")
        {
            Content = JsonContent.Create(new { pages }),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        return await client.SendAsync(request);
    }

    /// <summary>Carries the state of a job forward.</summary>
    private static async Task<HttpResponseMessage> PatchAsync(
        HttpClient client,
        Guid jobId,
        object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/ocr-jobs/{jobId}")
        {
            Content = JsonContent.Create(body),
        };

        request.Headers.Add("Idempotency-Key", "a-key-of-the-write");

        return await client.SendAsync(request);
    }
}
