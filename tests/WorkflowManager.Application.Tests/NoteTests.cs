using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Notes;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The notes of a correspondence: the level of a note never goes down, and the body of
/// the note is forbidden in the trail.
/// </summary>
public class NoteTests
{
    [Fact]
    public async Task The_note_carries_the_level_of_the_item()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Restricted);

        var response = await AddAsync(host, item.Correspondence.Id, CorrespondenceClassification.Normal);

        // The note is never less protected than the item it is about, so the downgrade
        // that was asked for is ignored.
        Assert.Equal("Restricted", response.Note.Classification);
    }

    [Fact]
    public async Task A_level_that_is_asked_for_is_taken()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        var response = await AddAsync(host, item.Correspondence.Id, CorrespondenceClassification.Secret);

        Assert.Equal("Secret", response.Note.Classification);
    }

    [Fact]
    public async Task The_record_of_the_request_carries_no_body()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        await AddAsync(host, item.Correspondence.Id);

        // The record of the note is the last one: the record of the creation of the item
        // came before it.
        var record = host.Audit.Events.Last();

        // The body of a note is forbidden in the trail (Annex E).
        Assert.DoesNotContain(
            record.Metadata.Keys,
            key => key.Contains("body", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            record.Metadata.Values,
            value => value.Contains("the body of the note", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("correspondence.note_added", record.Action);
    }

    [Fact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => AddAsync(host, item.Correspondence.Id, idempotencyKey: string.Empty));

        Assert.Contains(
            failure.Failures,
            entry => entry.Field == nameof(AddNoteRequest.IdempotencyKey));
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_write_a_note()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => AddAsync(host, item.Correspondence.Id));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceNote.Value, failure.Permission);
    }

    [Fact]
    public async Task The_notes_of_an_item_are_read_back()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var item = await GivenAsync(host, CorrespondenceClassification.Normal);

        await AddAsync(host, item.Correspondence.Id);

        var response = await host.Dispatcher.SendAsync<ListNotesRequest, ListNotesResponse>(
            new ListNotesRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                CorrespondenceId = item.Correspondence.Id,
            },
            CancellationToken.None);

        Assert.Single(response.Notes);
        Assert.Equal("the body of the note", response.Notes[0].Body);
    }

    /// <summary>Grants the permissions of the notes to the caller of the test.</summary>
    private static void Grant(TestHost host)
    {
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceRead);

        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceNote);
    }

    /// <summary>Puts an item in the store of the test, at the level the test needs.</summary>
    private static async Task<CreateCorrespondenceResponse> GivenAsync(
        TestHost host,
        CorrespondenceClassification classification)
    {
        // The item of the test is the fixture of the test, so the permission to create it
        // is granted here and not by the test that is about another permission.
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowCorrespondenceCreate);

        var created = await host.Dispatcher.SendAsync<CreateCorrespondenceRequest, CreateCorrespondenceResponse>(
            new CreateCorrespondenceRequest
            {
                TenantId = "tenant-1",
                HolderUserId = "user-1",
                Type = CorrespondenceType.Outgoing,
                Subject = "the subject of the item",
                Classification = classification,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

        return created;
    }

    /// <summary>Writes the note of the test.</summary>
    private static Task<AddNoteResponse> AddAsync(
        TestHost host,
        Guid correspondenceId,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal,
        string idempotencyKey = "a-key-of-the-write") =>
        host.Dispatcher.SendAsync<AddNoteRequest, AddNoteResponse>(
            new AddNoteRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                CorrespondenceId = correspondenceId,
                Body = "the body of the note",
                RequestedClassification = classification,
                IdempotencyKey = idempotencyKey,
            },
            CancellationToken.None);
}
