using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The default-deny of the total order of the levels (§4.5) over **every** surface of the
/// platform that carries one, in **one** place.
/// </summary>
/// <remarks>
/// The gate <c>G5</c> of the go/no-go pack asks that the default-deny holds "across
/// lists, search, links (read-time <c>max()</c>), exports, OCR, AI, workflows, tasks,
/// templates, and signatures". The surfaces are proved one by one today, in the test
/// file of each of them — and a proof that lives next to its surface cannot say whether
/// the surfaces agree with one another.
/// <para>
/// This suite is the cross-surface proof: it seeds the **same** items of the **three**
/// levels and walks the surfaces one after the other, so a surface that forgot the rule
/// is caught beside the surfaces that carry it. The rule of each surface is the rule of
/// the house, and they are not all the same rule:
/// </para>
/// <list type="bullet">
/// <item>the **lists** and the **search** exclude a level above the default one, and a
/// cleared caller sees it when it asks for it on that call (<c>include_restricted</c>); a
/// caller that asks without the clearance is refused, and the **count** of a box never
/// moves with the level of an item;</item>
/// <item>the **item** and its **attachments**, its **notes** and its **history** are
/// behind the same gate: a caller that may not see the level of the item does not read
/// it, and the refusal does not say whether the item exists;</item>
/// <item>the **links** carry the protection of the higher of the levels of their two
/// sides, and the protection is computed at the moment of the read — the link is a fact
/// about two items, and the fact is what the reader is told;</item>
/// <item>the **tasks** and the **stages of their approvals** exclude a level above the
/// default one, and the clearance of the tasks is a permission of its own;</item>
/// <item>the **templates** and the **records of the signatures** exclude a level above
/// the default one, and each of them has a clearance of its own — there is no
/// <c>include_restricted</c> on those two, because the clearance of the studio and the
/// clearance of the signatures are asked once for the tenant;</item>
/// <item>the **pages of the OCR** and the **shared index** leave a level above the
/// default one out: the rows of the index are refused and counted, and the pages of such
/// a level are not read;</item>
/// <item>the **runs of the AI** carry the **effective** level: the higher of the level of
/// the item and the level that was asked for, so a downgrade is ignored.</item>
/// </list>
/// <para>
/// The **workflows** carry no level at all — §4.5 names the workflow *variable*, and no
/// aggregate of the workflow carries one — so the default-deny has nothing to exclude
/// there. The suite says so rather than pretending that it filters something.
/// </para>
/// <para>
/// The surfaces that the CMS repository owns — the exports, the relay of the OCR and the
/// rules of the runs of the AI — are proved there, in the card <c>CMS-126</c>.
/// </para>
/// </remarks>
public sealed class Section45ExclusionSuiteTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public Section45ExclusionSuiteTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_lists_of_the_caller_carry_no_item_of_a_level_they_may_not_see()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync();

        await CreateDraftAsync(client, "Normal");
        await CreateDraftAsync(client, "Secret");
        await CreateDraftAsync(client, "Restricted");

        var boxes = await ReadJsonAsync(client, "/api/v1/boxes");

        // The count of a box is the count of the caller, and the level of an item does
        // not change it.
        Assert.Equal(1, CountOf(boxes, "drafts"));

        var page = await ReadJsonAsync(client, "/api/v1/boxes/drafts/correspondences");

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal("Normal", ClassificationOf(page, 0));
    }

    [PostgresFact]
    public async Task A_cleared_caller_that_asks_sees_the_items_of_every_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync(clearance: true);

        await CreateDraftAsync(client, "Normal");
        await CreateDraftAsync(client, "Secret");
        await CreateDraftAsync(client, "Restricted");

        var page = await ReadJsonAsync(
            client,
            "/api/v1/boxes/drafts/correspondences?include_restricted=true");

        Assert.Equal(3, page.GetProperty("total_count").GetInt32());

        var levels = page.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("classification").GetString()!)
            .OrderBy(level => level, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(["Normal", "Restricted", "Secret"], levels);
    }

    [PostgresFact]
    public async Task The_count_of_a_box_does_not_move_with_the_level_of_its_items()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync(clearance: true);

        await CreateDraftAsync(client, "Normal");
        await CreateDraftAsync(client, "Secret");

        var boxes = await ReadJsonAsync(client, "/api/v1/boxes");

        // The count is asked without the level, so a cleared caller is told the same
        // count as everybody else: the count of the caller and not of the clearance.
        Assert.Equal(1, CountOf(boxes, "drafts"));
    }

    [PostgresFact]
    public async Task A_caller_that_is_not_cleared_is_refused_when_it_asks_for_a_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync();

        await CreateDraftAsync(client, "Secret");

        var response = await client.GetAsync(
            "/api/v1/boxes/drafts/correspondences?include_restricted=true");

        // The refusal says that the permission was denied and nothing else: the caller
        // must not learn whether such an item exists.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_search_carries_no_hit_of_a_level_the_caller_may_not_see()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantIndexedAsync();

        await CreateIndexedItemAsync(client, "Normal", "the invoice of the supplier");
        await CreateIndexedItemAsync(client, "Secret", "the invoice of the secret");
        await CreateIndexedItemAsync(client, "Restricted", "the invoice of the restricted");

        var page = await ReadJsonAsync(client, "/api/v1/search?q=invoice");

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal("Normal", ClassificationOf(page, 0));
    }

    [PostgresFact]
    public async Task A_cleared_caller_that_asks_sees_the_hits_of_every_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantIndexedAsync(clearance: true);

        await CreateIndexedItemAsync(client, "Normal", "the invoice of the supplier");
        await CreateIndexedItemAsync(client, "Secret", "the invoice of the secret");

        var page = await ReadJsonAsync(client, "/api/v1/search?q=invoice&include_restricted=true");

        Assert.Equal(2, page.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task An_item_of_a_level_the_caller_may_not_see_is_not_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync();

        var secret = await CreateDraftAsync(client, "Secret");

        var response = await client.GetAsync($"/api/v1/correspondences/{secret}");

        // The refusal does not say whether the item exists: it says the same thing as
        // an item that is not there.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_cleared_caller_reads_the_item_of_a_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync(clearance: true);

        var secret = await CreateDraftAsync(client, "Secret");

        var item = await ReadJsonAsync(client, $"/api/v1/correspondences/{secret}");

        Assert.Equal("Secret", item.GetProperty("classification").GetString());
    }

    [PostgresFact]
    public async Task The_attachments_of_an_item_of_a_level_the_caller_may_not_see_are_not_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync();

        var secret = await CreateDraftAsync(client, "Secret");

        var response = await client.GetAsync($"/api/v1/correspondences/{secret}/attachments");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_notes_of_an_item_of_a_level_the_caller_may_not_see_are_not_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync();

        var secret = await CreateDraftAsync(client, "Secret");

        var response = await client.GetAsync($"/api/v1/correspondences/{secret}/notes");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_history_of_an_item_of_a_level_the_caller_may_not_see_is_not_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync();

        var secret = await CreateDraftAsync(client, "Secret");

        var response = await client.GetAsync($"/api/v1/correspondences/{secret}/tracking");

        // The history of an item is behind the same gate as the item itself: the steps
        // it went through and the transfers that carried it are facts about it.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_protection_of_a_link_is_the_higher_of_the_levels_of_its_two_sides()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantCorrespondenceAsync(clearance: true);
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Link");

        var normal = await CreateDraftAsync(client, "Normal");
        var secret = await CreateDraftAsync(client, "Secret");

        await CreateLinkAsync(client, normal, secret);

        var page = await ReadJsonAsync(client, $"/api/v1/correspondences/{normal}/links");

        // The protection is computed at the moment of the read, and it is never stored:
        // a link can never be less protected than the item it points at (§4.5).
        Assert.Equal("Secret", ClassificationOf(page, 0));

        // The other side of the same link carries the same protection.
        var other = await ReadJsonAsync(client, $"/api/v1/correspondences/{secret}/links");

        Assert.Equal("Secret", ClassificationOf(other, 0));
    }

    [PostgresFact]
    public async Task The_queues_of_the_tasks_carry_no_task_of_a_level_the_caller_may_not_see()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantTasksAsync();

        GivenTask("Normal");
        GivenTask("Secret");
        GivenTask("Restricted");

        var page = await ReadJsonAsync(client, "/api/v1/tasks");

        // A task of a level the caller may not see is neither listed nor counted.
        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal("Normal", ClassificationOf(page, 0));
    }

    [PostgresFact]
    public async Task A_cleared_caller_that_asks_sees_the_tasks_of_every_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantTasksAsync(clearance: true);

        GivenTask("Normal");
        GivenTask("Secret");
        GivenTask("Restricted");

        var page = await ReadJsonAsync(client, "/api/v1/tasks?include_restricted=true");

        Assert.Equal(3, page.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task A_caller_that_is_not_cleared_is_refused_when_it_asks_for_a_task_of_a_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantTasksAsync();

        GivenTask("Secret");

        var response = await client.GetAsync("/api/v1/tasks?include_restricted=true");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task The_stages_of_the_approvals_carry_no_stage_of_a_level_the_caller_may_not_see()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantTasksAsync();

        var taskId = GivenTask("Normal");

        GivenStage(taskId, "Normal", 1);
        GivenStage(taskId, "Secret", 2);

        var page = await ReadJsonAsync(client, "/api/v1/approval-steps");

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal("Normal", ClassificationOf(page, 0));
    }

    [PostgresFact]
    public async Task The_studio_of_the_templates_carries_no_template_of_a_level_the_caller_may_not_see()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The studio refuses a template of a level the caller may not see, so the
        // template of the level above the default one is written while the caller is
        // cleared — and the clearance is taken away before the list is read.
        await GrantTemplatesAsync(clearance: true);

        await CreateTemplateAsync(client, "Normal");
        await CreateTemplateAsync(client, "Secret");

        RevokePermissionAsync("Workflow.DocumentTemplate.ReadRestricted");

        var page = await ReadJsonAsync(client, "/api/v1/document-templates");

        // The clearance of the studio is asked once for the tenant: a template of a level
        // the caller may not see is simply not there.
        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal("Normal", ClassificationOf(page, 0));
    }

    [PostgresFact]
    public async Task A_cleared_caller_sees_the_templates_of_every_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantTemplatesAsync(clearance: true);

        await CreateTemplateAsync(client, "Normal");
        await CreateTemplateAsync(client, "Secret");

        var page = await ReadJsonAsync(client, "/api/v1/document-templates");

        Assert.Equal(2, page.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task The_signatures_of_a_document_carry_no_record_of_a_level_the_caller_may_not_see()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The record of a signature of a level above the default one is refused without
        // the clearance, so it is written while the caller is cleared — and the clearance
        // is taken away before the list is read.
        await GrantSignaturesAsync(clearance: true);

        GivenARenderedDocument("document-1", "Normal");

        await CreateSignatureAsync(client, "document-1", "Normal");
        await CreateSignatureAsync(client, "document-1", "Secret");

        RevokePermissionAsync("Workflow.SignatureRecord.ReadRestricted");

        var page = await ReadJsonAsync(client, "/api/v1/documents/document-1/signatures");

        Assert.Equal(1, page.GetProperty("total_count").GetInt32());
        Assert.Equal("Normal", ClassificationOf(page, 0));
    }

    [PostgresFact]
    public async Task A_cleared_caller_sees_the_signatures_of_every_level()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantSignaturesAsync(clearance: true);

        GivenARenderedDocument("document-1", "Normal");

        await CreateSignatureAsync(client, "document-1", "Normal");
        await CreateSignatureAsync(client, "document-1", "Secret");

        var page = await ReadJsonAsync(client, "/api/v1/documents/document-1/signatures");

        Assert.Equal(2, page.GetProperty("total_count").GetInt32());
    }

    [PostgresFact]
    public async Task The_shared_index_of_the_ocr_leaves_the_rows_of_a_level_out_and_counts_them()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantOcrAsync();

        var normal = await CreateIndexedItemAsync(client, "Normal", "the text of the normal page");
        var secret = await CreateIndexedItemAsync(client, "Secret", "the text of the secret page");

        var index = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ocr-index")
        {
            Content = JsonContent.Create(new
            {
                entries = new[]
                {
                    new
                    {
                        correspondence_id = normal,
                        attachment_id = AttachmentIdOf(normal),
                        page_no = 2,
                        text = "the text of the normal page",
                        classification = "Normal",
                    },
                    new
                    {
                        correspondence_id = secret,
                        attachment_id = AttachmentIdOf(secret),
                        page_no = 2,
                        text = "the text of the secret page",
                        classification = "Secret",
                    },
                },
            }),
        };

        index.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var response = await client.SendAsync(index);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var answer = JsonSerializer.Deserialize<JsonElement>(body);

        // The row of a level above the default one is refused and counted: it stays out
        // of the shared index, and the count of the skipped rows says so.
        Assert.Equal(1, answer.GetProperty("indexed_count").GetInt32());
        Assert.Equal(1, answer.GetProperty("skipped_count").GetInt32());
    }

    [PostgresFact]
    public async Task The_pages_of_the_ocr_of_a_level_the_caller_may_not_see_are_not_read()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await GrantOcrAsync();

        var jobId = await CreateOcrJobAsync(client);

        await PutOcrPagesAsync(client, jobId, "Normal");
        await PutOcrPagesAsync(client, jobId, "Secret");

        var response = await client.GetAsync($"/api/v1/ocr-jobs/{jobId}/pages");

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        // The text of a page of a level above the default one is not read by a caller
        // that may not see that level. The route answers with the pages themselves, and
        // the count of the answer is the count of the pages the caller may read.
        Assert.Single(page.EnumerateArray());
    }

    [PostgresFact]
    public async Task The_level_of_a_run_of_the_ai_is_the_higher_of_the_two_levels()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.AiRun");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        var secret = await CreateDraftAsync(client, "Secret");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ai-runs")
        {
            Content = JsonContent.Create(new
            {
                run_id = "run-of-the-test",
                correspondence_id = secret,
                classification = "Normal",
                status = "queued",
            }),
        };

        request.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var run = JsonSerializer.Deserialize<JsonElement>(body);

        // A downgrade is ignored: the row of the run is the evidence of what was sent to
        // the model, and a row that says less than the item carried would be a false
        // record (§4.5).
        Assert.Equal("Secret", run.GetProperty("classification").GetString());

        var rows = _factory.Query("""SELECT "Classification" FROM workflow_mgr.ai_runs;""");

        Assert.Equal("Secret", Assert.Single(rows)["Classification"]);
    }

    /// <summary>
    /// Grants the permissions of the items of the caller, and the clearance of the levels
    /// above the default one when the test needs it.
    /// </summary>
    private static async Task GrantCorrespondenceAsync(bool clearance = false)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");

        if (clearance)
        {
            await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.ReadRestricted");
        }
    }

    /// <summary>Grants the permissions of the tasks and of their stages.</summary>
    private static async Task GrantTasksAsync(bool clearance = false)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Task.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Approval.Decide");

        if (clearance)
        {
            await ApiTestData.GrantPermissionAsync("Workflow.Task.ReadRestricted");
        }
    }

    /// <summary>Grants the permissions of the studio of the templates.</summary>
    private static async Task GrantTemplatesAsync(bool clearance = false)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.Write");

        if (clearance)
        {
            await ApiTestData.GrantPermissionAsync("Workflow.DocumentTemplate.ReadRestricted");
        }
    }

    /// <summary>Grants the permissions of the records of the signatures.</summary>
    private static async Task GrantSignaturesAsync(bool clearance = false)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.SignatureRecord.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.SignatureRecord.Write");

        if (clearance)
        {
            await ApiTestData.GrantPermissionAsync("Workflow.SignatureRecord.ReadRestricted");
        }
    }

    /// <summary>Grants the permissions of the jobs of the OCR and of their index.</summary>
    private static async Task GrantOcrAsync()
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Ocr");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
    }

    /// <summary>
    /// Grants the permissions of an item that the search finds: the item, its enclosure
    /// and the row of the index.
    /// </summary>
    private static async Task GrantIndexedAsync(bool clearance = false)
    {
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Create");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Read");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Attach");
        await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.Ocr");

        if (clearance)
        {
            await ApiTestData.GrantPermissionAsync("Workflow.Correspondence.ReadRestricted");
        }
    }

    /// <summary>
    /// Takes a permission away from the caller of the test.
    /// </summary>
    /// <remarks>
    /// A clearance that was granted is taken away the way it is granted: the entries of
    /// the access control of the tenant carry it, and the entries are rows.
    /// </remarks>
    /// <param name="permissionKey">The key of the permission.</param>
    private void RevokePermissionAsync(string permissionKey)
    {
        _factory.Execute(
            """
            DELETE FROM workflow_mgr.aces
            WHERE "SubjectType" = 'User' AND "SubjectId" = @user AND "PermissionKey" = @permission;
            """,
            ("@user", "user-1"),
            ("@permission", permissionKey));
    }

    /// <summary>Creates a draft of the caller and answers with its identity.</summary>
    private async Task<Guid> CreateDraftAsync(HttpClient client, string classification)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/correspondences")
        {
            Content = JsonContent.Create(new
            {
                correspondence_type = "incoming",
                subject = "the subject of the item",
                body = "the body of the item",
                classification,
            }),
        };

        request.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>
    /// Creates a draft of the caller with an enclosure, so that the search and the jobs of
    /// the OCR have something to point at.
    /// </summary>
    private async Task<(Guid CorrespondenceId, Guid AttachmentId)> CreateItemWithAttachmentAsync(
        HttpClient client,
        string classification)
    {
        var correspondenceId = await CreateDraftAsync(client, classification);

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
                classification,
                // The key of the clean object lies under the prefix of the level of the
                // item (§4.5).
                storage_key = $"{PrefixOf(classification)}the-scan.pdf",
            }),
        };

        attach.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var attached = await client.SendAsync(attach);
        var attachedBody = await attached.Content.ReadAsStringAsync();

        Assert.True(
            attached.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)attached.StatusCode}: {attachedBody}");

        var attachmentId = JsonSerializer.Deserialize<JsonElement>(attachedBody).GetProperty("id").GetGuid();

        Attachments[correspondenceId] = attachmentId;

        return (correspondenceId, attachmentId);
    }

    /// <summary>
    /// Creates a draft of the caller with an attachment and a row of the index, so that
    /// the search finds it.
    /// </summary>
    private async Task<Guid> CreateIndexedItemAsync(HttpClient client, string classification, string text)
    {
        var (correspondenceId, attachmentId) =
            await CreateItemWithAttachmentAsync(client, classification);

        // The page of the index carries the level it was read at. A page of a level above
        // the default one stays out of the shared index, so the row that is indexed here
        // is one of the default level and the level of the item is the one that gates
        // the answer of the search.
        var index = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ocr-index")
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
                        text,
                        classification = "Normal",
                    },
                },
            }),
        };

        index.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var indexed = await client.SendAsync(index);
        var indexedBody = await indexed.Content.ReadAsStringAsync();

        Assert.True(
            indexed.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)indexed.StatusCode}: {indexedBody}");

        return correspondenceId;
    }

    /// <summary>The attachments of the items of the test, by the item they belong to.</summary>
    private Dictionary<Guid, Guid> Attachments { get; } = [];

    /// <summary>The attachment of an item of the test.</summary>
    private Guid AttachmentIdOf(Guid correspondenceId) => Attachments[correspondenceId];

    /// <summary>Links two items of the caller.</summary>
    private async Task CreateLinkAsync(HttpClient client, Guid source, Guid target)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/correspondences/{source}/links")
        {
            Content = JsonContent.Create(new
            {
                linked_correspondence_id = target,
                link_type = "related",
            }),
        };

        request.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    /// <summary>
    /// Raises a task in the store of the platform and answers with its identity.
    /// </summary>
    private Guid GivenTask(string classification)
    {
        var taskId = Guid.NewGuid();

        _factory.Execute(
            """
            INSERT INTO workflow_mgr.cms_tasks
                ("Id", "TenantId", "Title", "Status", "Classification", "CreatedBy", "CreatedAtUtc", "UpdatedAtUtc", "RowVersion")
            VALUES
                (@id, @tenant, 'Read the item and answer it', 'open', @classification, 'user-1', now(), now(), 0);
            """,
            ("id", taskId),
            ("tenant", ApiFactory.TenantId),
            ("classification", classification));

        return taskId;
    }

    /// <summary>
    /// Raises a stage of an approval in the store of the platform and answers with its
    /// identity.
    /// </summary>
    /// <remarks>
    /// The number of the stage is a part of the identity of the row: the stages of one
    /// task are numbered, and two stages of the same number for the same officer are one
    /// stage and not two.
    /// </remarks>
    private Guid GivenStage(Guid taskId, string classification, int stageNo)
    {
        var approvalId = Guid.NewGuid();

        _factory.Execute(
            """
            INSERT INTO workflow_mgr.approval_steps
                ("Id", "TenantId", "TaskId", "StageNo", "Mode", "RequiredCount", "ApproverUserId", "Decision",
                 "Classification", "CreatedBy", "CreatedAtUtc", "UpdatedAtUtc", "RowVersion")
            VALUES
                (@id, @tenant, @task, @stage, 'sequential', 1, 'user-1', 'pending',
                 @classification, 'user-1', now(), now(), 0);
            """,
            ("id", approvalId),
            ("tenant", ApiFactory.TenantId),
            ("task", taskId),
            ("stage", stageNo),
            ("classification", classification));

        return approvalId;
    }

    /// <summary>Drafts a template of the studio and answers with its identity.</summary>
    private async Task<Guid> CreateTemplateAsync(HttpClient client, string classification)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/document-templates")
        {
            Content = JsonContent.Create(new
            {
                code = $"letter-{Guid.NewGuid()}",
                name_ar = "خطاب",
                name_en = "Letter",
                kind = "docx",
                classification,
            }),
        };

        request.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>
    /// Puts a rendered document of the test in the store of the platform.
    /// </summary>
    private void GivenARenderedDocument(string documentId, string classification)
    {
        _factory.Execute(
            """
            INSERT INTO workflow_mgr.rendered_documents
                ("Id", "TenantId", "DocumentId", "TemplateId", "VersionNumber", "Sha256",
                 "StorageKey", "Classification", "RenderedBy", "RenderedAtUtc")
            VALUES
                (gen_random_uuid(), 'tenant-1', @document, gen_random_uuid(), 1, 'abc123',
                 'av-clean/normal/rendered/@document/v1.docx', @classification, 'user-1', now());
            """,
            ("@document", documentId),
            ("@classification", classification));
    }

    /// <summary>Records the signature of a document and answers with the record.</summary>
    /// <remarks>
    /// The hash of the rendered file is a part of the identity of the signature: the same
    /// bytes of the same document are one signature and not two. The two records of the
    /// test therefore carry two hashes.
    /// </remarks>
    private async Task CreateSignatureAsync(HttpClient client, string documentId, string classification)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/signature-records")
        {
            Content = JsonContent.Create(new
            {
                document_id = documentId,
                method = "pki_x509",
                status = "valid",
                cert_thumbprint = "AB:CD",
                timestamp_token = "a-token-of-a-time-stamp",
                rendered_pdf_sha256 = new string(classification == "Normal" ? 'b' : 'c', 64),
                classification,
                signature = Convert.ToBase64String([1, 2, 3]),
            }),
        };

        request.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    /// <summary>Raises a job of the OCR and answers with its identity.</summary>
    private async Task<Guid> CreateOcrJobAsync(HttpClient client)
    {
        // The job points at an enclosure of the caller: a job that points at nothing is
        // refused.
        var item = await CreateItemWithAttachmentAsync(client, "Normal");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ocr-jobs")
        {
            Content = JsonContent.Create(new
            {
                correspondence_id = item.CorrespondenceId,
                attachment_id = item.AttachmentId,
            }),
        };

        request.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetGuid();
    }

    /// <summary>Writes the pages of a job of the OCR at the level that is named.</summary>
    private async Task PutOcrPagesAsync(HttpClient client, Guid jobId, string classification)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/ocr-jobs/{jobId}/pages")
        {
            Content = JsonContent.Create(new
            {
                pages = new[]
                {
                    new
                    {
                        page_no = classification == "Normal" ? 1 : 2,
                        text = "the text of the page",
                        confidence = 0.95,
                        language = "ar",
                        classification,
                    },
                },
            }),
        };

        request.Headers.Add("Idempotency-Key", $"a-key-of-the-write-{Guid.NewGuid()}");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");
    }

    /// <summary>Reads a route of the service and answers with its body.</summary>
    private static async Task<JsonElement> ReadJsonAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    /// <summary>The count of the box with that name.</summary>
    private static int CountOf(JsonElement boxes, string boxId) =>
        boxes.GetProperty("boxes")
            .EnumerateArray()
            .Single(box => box.GetProperty("id").GetString() == boxId)
            .GetProperty("count")
            .GetInt32();

    /// <summary>The level of the item at that place of the page.</summary>
    private static string ClassificationOf(JsonElement page, int index) =>
        page.GetProperty("items")
            .EnumerateArray()
            .ElementAt(index)
            .GetProperty("classification")
            .GetString()!;

    /// <summary>The prefix of the clean objects of a level (§4.5).</summary>
    private static string PrefixOf(string classification) =>
        classification switch
        {
            "Secret" => "av-clean/secret/",
            "Restricted" => "av-clean/restricted/",
            _ => "av-clean/normal/",
        };
}
