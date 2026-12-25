using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The links between two correspondences: the pair of the items of the same matter is
/// stored once, a chain of answers may not close on itself, and the protection of a link
/// is the higher of the levels of the two items.
/// </summary>
public class LinkTests
{
    [Fact]
    public async Task The_link_is_created_and_the_row_is_written()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host);
        var target = await GivenAsync(host);

        var response = await LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id);

        Assert.Equal("related", response.Link.LinkType);
        Assert.Equal(source.Correspondence.Id, response.Link.CorrespondenceId);
        Assert.Equal(target.Correspondence.Id, response.Link.LinkedCorrespondenceId);

        var link = Assert.Single(host.Links.Links.Values);

        // The row holds the pair, in the canonical order of the link of two items of the
        // same matter.
        Assert.Equal(
            new[] { source.Correspondence.Id, target.Correspondence.Id }.OrderBy(id => id),
            new[] { link.CorrespondenceId, link.LinkedCorrespondenceId });
    }

    [Fact]
    public async Task The_link_of_two_items_of_the_same_matter_is_stored_in_a_canonical_order()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host);
        var target = await GivenAsync(host);

        await LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id);

        // The pair is stored with the smaller identifier first, so the same pair is
        // stored once whichever side created it.
        var link = Assert.Single(host.Links.Links.Values);

        Assert.Equal(
            new[] { source.Correspondence.Id, target.Correspondence.Id }.OrderBy(id => id),
            new[] { link.CorrespondenceId, link.LinkedCorrespondenceId });
    }

    [Fact]
    public async Task The_link_of_two_items_of_the_same_matter_is_read_from_either_side()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host);
        var target = await GivenAsync(host);

        await LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id);

        var listed = await ListAsync(host, target.Correspondence.Id);

        // The link is shown from the other side as well: the item it was read from is the
        // one the caller asked for.
        var link = Assert.Single(listed.Items);

        Assert.Equal(target.Correspondence.Id, link.CorrespondenceId);
        Assert.Equal(source.Correspondence.Id, link.LinkedCorrespondenceId);
    }

    [Fact]
    public async Task The_protection_of_a_link_is_the_higher_of_the_levels_of_the_two_items()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host, CorrespondenceClassification.Normal);
        var target = await GivenAsync(host, CorrespondenceClassification.Restricted);

        await LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id);

        var listed = await ListAsync(host, source.Correspondence.Id);

        // The level of the link is computed at read time: it is never a stored value,
        // and a link is never less protected than the item it points at (§4.5).
        var link = Assert.Single(listed.Items);

        Assert.Equal("Restricted", link.Classification);
    }

    [Fact]
    public async Task An_item_may_not_be_linked_to_itself()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host);

        var failure = await Assert.ThrowsAsync<LinkRefusedException>(
            () => LinkAsync(host, source.Correspondence.Id, source.Correspondence.Id));

        Assert.Equal(nameof(CreateCorrespondenceLinkRequest.LinkedCorrespondenceId), failure.Field);
        Assert.Empty(host.Links.Links);
    }

    [Fact]
    public async Task A_chain_of_answers_may_not_close_on_itself()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var first = await GivenAsync(host);
        var second = await GivenAsync(host);

        // The first item answers the second one.
        await LinkAsync(host, first.Correspondence.Id, second.Correspondence.Id, CorrespondenceLinkType.ReplyTo);

        // The second one may not answer the first one: the chain would close.
        var failure = await Assert.ThrowsAsync<LinkRefusedException>(
            () => LinkAsync(host, second.Correspondence.Id, first.Correspondence.Id, CorrespondenceLinkType.ReplyTo));

        Assert.Equal(nameof(CreateCorrespondenceLinkRequest.LinkedCorrespondenceId), failure.Field);
        Assert.Single(host.Links.Links);
    }

    [Fact]
    public async Task A_link_between_two_items_of_the_same_matter_is_never_a_cycle()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var first = await GivenAsync(host);
        var second = await GivenAsync(host);

        await LinkAsync(host, first.Correspondence.Id, second.Correspondence.Id);

        // The link of the same matter is symmetric, so the other side is the same link
        // and not a cycle.
        var failure = await Assert.ThrowsAsync<DomainConflictException>(
            () => LinkAsync(host, second.Correspondence.Id, first.Correspondence.Id));

        Assert.Contains("already linked", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_same_pair_may_not_be_linked_twice()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host);
        var target = await GivenAsync(host);

        await LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id);

        var failure = await Assert.ThrowsAsync<DomainConflictException>(
            () => LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id));

        Assert.Contains("already linked", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Single(host.Links.Links);
    }

    [Fact]
    public async Task A_link_to_an_item_that_is_not_there_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host);

        var failure = await Assert.ThrowsAsync<ResourceNotFoundException>(
            () => LinkAsync(host, source.Correspondence.Id, Guid.NewGuid()));

        Assert.Contains("is not there", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(host.Links.Links);
    }

    [Fact]
    public async Task A_caller_without_the_permission_cannot_link_two_items()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host, link: false);

        var source = await GivenAsync(host);
        var target = await GivenAsync(host);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id));

        Assert.Equal(PermissionKey.WorkflowCorrespondenceLink.Value, failure.Permission);
        Assert.Empty(host.Links.Links);
    }

    [Fact]
    public async Task The_link_is_removed_and_the_row_is_gone()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host);
        var target = await GivenAsync(host);

        await LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id);

        await UnlinkAsync(host, source.Correspondence.Id, target.Correspondence.Id);

        Assert.Empty(host.Links.Links);

        var listed = await ListAsync(host, source.Correspondence.Id);

        Assert.Empty(listed.Items);
    }

    [Fact]
    public async Task The_record_of_the_request_carries_no_subject_and_no_body()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var source = await GivenAsync(host);
        var target = await GivenAsync(host);

        await LinkAsync(host, source.Correspondence.Id, target.Correspondence.Id);

        var record = host.Audit.Events.Last();

        Assert.Equal("correspondence.linked", record.Action);
        Assert.DoesNotContain(
            record.Metadata.Values,
            value => value.Contains("the subject of the item", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Grants the permissions of the links to the caller of the test.
    /// </summary>
    /// <param name="host">The host of the test.</param>
    /// <param name="link">
    /// Whether the permission of the links is granted: the test that is about the refusal
    /// of the permission grants everything else.
    /// </param>
    private static void Grant(TestHost host, bool link = true)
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
            PermissionKey.WorkflowCorrespondenceCreate);

        if (link)
        {
            AclTestData.Grant(
                host.Acls,
                "tenant-1",
                "user-1",
                SubjectType.User,
                PermissionKey.WorkflowCorrespondenceLink);
        }
    }

    /// <summary>Puts an item in the store of the test.</summary>
    private static async Task<CreateCorrespondenceResponse> GivenAsync(
        TestHost host,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal)
    {
        return await host.Dispatcher.SendAsync<CreateCorrespondenceRequest, CreateCorrespondenceResponse>(
            new CreateCorrespondenceRequest
            {
                TenantId = "tenant-1",
                HolderUserId = "user-1",
                Type = CorrespondenceType.Incoming,
                Subject = "the subject of the item",
                Classification = classification,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);
    }

    /// <summary>Links the two items of the test.</summary>
    private static Task<CreateCorrespondenceLinkResponse> LinkAsync(
        TestHost host,
        Guid correspondenceId,
        Guid linkedCorrespondenceId,
        CorrespondenceLinkType linkType = CorrespondenceLinkType.Related) =>
        host.Dispatcher.SendAsync<CreateCorrespondenceLinkRequest, CreateCorrespondenceLinkResponse>(
            new CreateCorrespondenceLinkRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                CorrespondenceId = correspondenceId,
                LinkedCorrespondenceId = linkedCorrespondenceId,
                LinkType = linkType,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);

    /// <summary>Reads the links of an item of the test.</summary>
    private static Task<ListCorrespondenceLinksResponse> ListAsync(
        TestHost host,
        Guid correspondenceId) =>
        host.Dispatcher.SendAsync<ListCorrespondenceLinksRequest, ListCorrespondenceLinksResponse>(
            new ListCorrespondenceLinksRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                CorrespondenceId = correspondenceId,
            },
            CancellationToken.None);

    /// <summary>Removes a link of the test.</summary>
    private static Task<RemoveCorrespondenceLinkResponse> UnlinkAsync(
        TestHost host,
        Guid correspondenceId,
        Guid linkedCorrespondenceId) =>
        host.Dispatcher.SendAsync<RemoveCorrespondenceLinkRequest, RemoveCorrespondenceLinkResponse>(
            new RemoveCorrespondenceLinkRequest
            {
                TenantId = "tenant-1",
                UserId = "user-1",
                CorrespondenceId = correspondenceId,
                LinkedCorrespondenceId = linkedCorrespondenceId,
                LinkType = CorrespondenceLinkType.Related,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);
}
