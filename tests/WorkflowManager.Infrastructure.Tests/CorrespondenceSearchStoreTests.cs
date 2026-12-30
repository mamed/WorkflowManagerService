using System.Net;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Ocr;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The search over the clean text of the OCR, in the store of the platform.
/// </summary>
/// <remarks>
/// The store is read against the local PostgreSQL, because the search is a query and a
/// query is only proved by the database that answers it: the two halves of the search —
/// the vector and the trigram — are two ways of the same index, and the folding of the
/// Arabic is a function of the database.
/// </remarks>
public class CorrespondenceSearchStoreTests : IAsyncLifetime
{
    private const string TenantId = "tenant-1";

    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        PostgresDatabase.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_word_of_the_page_is_found()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-1");

        var page = await SearchAsync(host, "invoice", "user-1");

        Assert.Equal(1, page.Total);
        Assert.Single(page.Items);
        Assert.Equal("the invoice of the supplier", page.Items[0].Subject);
        Assert.Contains("invoice", page.Items[0].Snippet);
    }

    [PostgresFact]
    public async Task The_word_that_the_ocr_read_wrongly_is_still_found()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoise of the supplier", holderUserId: "user-1");

        var page = await SearchAsync(host, "invoice", "user-1");

        // The trigram half of the search: the word of the query and the word of the page
        // have enough in common, even though the OCR read the letter wrongly.
        Assert.Equal(1, page.Total);
    }

    [PostgresFact]
    public async Task The_arabic_word_is_found_however_it_is_written()
    {
        using var host = new IntegrationTestHost();

        // The page was written with the marks of the pronunciation and with the hamza of
        // the alef; the query carries neither.
        await GivenAsync(host, "مُرَاسَلَةٌ إِلَى الْقِسْم", holderUserId: "user-1");

        var page = await SearchAsync(host, "مراسله", "user-1");

        Assert.Equal(1, page.Total);
    }

    [PostgresFact]
    public async Task The_item_of_another_holder_is_not_found()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-2");

        var page = await SearchAsync(host, "invoice", "user-1");

        // The search covers the boxes of the caller, and a box belongs to a caller.
        Assert.Equal(0, page.Total);
        Assert.Empty(page.Items);
    }

    [PostgresFact]
    public async Task The_item_of_another_tenant_is_not_found()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(
            host,
            "the invoice of the supplier",
            holderUserId: "user-1",
            tenantId: "tenant-2");

        var page = await SearchAsync(host, "invoice", "user-1");

        Assert.Equal(0, page.Total);
    }

    [PostgresFact]
    public async Task The_item_of_a_level_the_caller_may_not_see_is_not_found()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(
            host,
            "the invoice of the supplier",
            holderUserId: "user-1",
            classification: CorrespondenceClassification.Secret);

        var page = await SearchAsync(host, "invoice", "user-1");

        // The default-deny of the total order (§4.5).
        Assert.Equal(0, page.Total);
    }

    [PostgresFact]
    public async Task A_cleared_caller_that_asks_finds_the_item_of_a_level()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(
            host,
            "the invoice of the supplier",
            holderUserId: "user-1",
            classification: CorrespondenceClassification.Secret);

        var page = await SearchAsync(
            host,
            "invoice",
            "user-1",
            includeRestricted: true);

        Assert.Equal(1, page.Total);
    }

    [PostgresFact]
    public async Task The_search_can_be_restricted_to_one_box()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-1");

        var page = await SearchAsync(host, "invoice", "user-1", box: CorrespondenceBox.Drafts);

        Assert.Equal(1, page.Total);

        // The item is a draft, so it is in no other box of its holder.
        var other = await SearchAsync(host, "invoice", "user-1", box: CorrespondenceBox.Inbox);

        Assert.Equal(0, other.Total);
    }

    [PostgresFact]
    public async Task The_search_can_be_restricted_to_one_state()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-1");

        var page = await SearchAsync(host, "invoice", "user-1", state: CorrespondenceState.Draft);

        Assert.Equal(1, page.Total);

        var other = await SearchAsync(host, "invoice", "user-1", state: CorrespondenceState.Sent);

        Assert.Equal(0, other.Total);
    }

    [PostgresFact]
    public async Task A_word_that_is_nowhere_finds_nothing()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-1");

        var page = await SearchAsync(host, "nothing", "user-1");

        Assert.Equal(0, page.Total);
    }

    [PostgresFact]
    public async Task The_item_the_caller_watches_is_found()
    {
        using var host = new IntegrationTestHost();

        // The item is held by another officer and the caller watches it: the search
        // covers the boxes of the caller, and the Follow Up box is one of them.
        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-2");

        await MembershipAsync(host, "user-1", CorrespondenceMembershipType.FollowUp);

        var page = await SearchAsync(host, "invoice", "user-1");

        Assert.Equal(1, page.Total);
    }

    [PostgresFact]
    public async Task The_item_the_caller_watches_is_found_in_the_follow_up_box()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-2");

        await MembershipAsync(host, "user-1", CorrespondenceMembershipType.FollowUp);

        var page = await SearchAsync(
            host,
            "invoice",
            "user-1",
            box: CorrespondenceBox.FollowUp);

        Assert.Equal(1, page.Total);

        var other = await SearchAsync(
            host,
            "invoice",
            "user-1",
            box: CorrespondenceBox.Drafts);

        Assert.Equal(0, other.Total);
    }

    [PostgresFact]
    public async Task The_days_of_the_caller_are_counted()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-1");

        var days = await host.Get<ICorrespondenceRepository>().CountDaysAsync(
            new CorrespondenceDashboardFilter(TenantId, "user-1", IncludeRestricted: false),
            DateOnly.FromDateTime(Now.UtcDateTime),
            DateOnly.FromDateTime(Now.UtcDateTime).AddDays(1),
            CancellationToken.None);

        // The item was created on that day, and it did not leave the office.
        var day = Assert.Single(days);
        Assert.Equal(1, day.Created);
        Assert.Equal(0, day.Sent);
    }

    [PostgresFact]
    public async Task The_days_of_another_caller_are_not_counted()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(host, "the invoice of the supplier", holderUserId: "user-2");

        var days = await host.Get<ICorrespondenceRepository>().CountDaysAsync(
            new CorrespondenceDashboardFilter(TenantId, "user-1", IncludeRestricted: false),
            DateOnly.FromDateTime(Now.UtcDateTime),
            DateOnly.FromDateTime(Now.UtcDateTime).AddDays(1),
            CancellationToken.None);

        Assert.Empty(days);
    }

    [PostgresFact]
    public async Task The_item_of_a_level_the_caller_may_not_see_is_not_counted()
    {
        using var host = new IntegrationTestHost();

        await GivenAsync(
            host,
            "the invoice of the supplier",
            holderUserId: "user-1",
            classification: CorrespondenceClassification.Secret);

        var days = await host.Get<ICorrespondenceRepository>().CountDaysAsync(
            new CorrespondenceDashboardFilter(TenantId, "user-1", IncludeRestricted: false),
            DateOnly.FromDateTime(Now.UtcDateTime),
            DateOnly.FromDateTime(Now.UtcDateTime).AddDays(1),
            CancellationToken.None);

        Assert.Empty(days);
    }

    /// <summary>
    /// Writes an item of the test and a page of its clean text, and commits them.
    /// </summary>
    private static async Task GivenAsync(
        IntegrationTestHost host,
        string text,
        string holderUserId,
        string tenantId = TenantId,
        CorrespondenceClassification classification = CorrespondenceClassification.Normal)
    {
        var correspondenceId = Guid.NewGuid();
        var attachmentId = Guid.NewGuid();

        await WriteAsync(
            host,
            """
            INSERT INTO workflow_mgr.correspondences
              ("Id", "TenantId", "HolderUserId", "CreatedByUserId", "Type", "State",
               "Classification", "Subject", "Body", "DraftPlaceholder", "RefNumber",
               "IsHidden", "CreatedAtUtc", "UpdatedAtUtc", "Version")
            VALUES
              (@id, @tenantId, @holderUserId, @holderUserId, 'outgoing', 'Draft',
               @classification, @subject, @body, @id, 'DGS/1/2026/1',
               false, @now, @now, 1);
            """,
            ("id", correspondenceId),
            ("tenantId", tenantId),
            ("holderUserId", holderUserId),
            ("classification", classification.ToWire()),
            ("subject", text),
            ("body", text),
            ("now", Now));

        await host.Get<IOcrIndexRepository>().UpsertAsync(
            OcrIndexEntry.Create(
                Guid.NewGuid(),
                tenantId,
                correspondenceId,
                attachmentId,
                1,
                text,
                classification,
                Now),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);
    }

    /// <summary>
    /// Writes a membership of the caller and commits it.
    /// </summary>
    /// <remarks>
    /// The membership is what puts an item in the CCed box and in the Follow Up box of
    /// the caller: the item is in no box of its holder, and the boxes of the caller are
    /// what the search covers.
    /// </remarks>
    private static async Task MembershipAsync(
        IntegrationTestHost host,
        string userId,
        CorrespondenceMembershipType membershipType)
    {
        await WriteAsync(
            host,
            """
            INSERT INTO workflow_mgr.correspondence_memberships
              ("Id", "TenantId", "CorrespondenceId", "UserId", "MembershipType", "CreatedAtUtc")
            SELECT gen_random_uuid(), @tenantId, c."Id", @userId, @membershipType, @now
            FROM workflow_mgr.correspondences c
            LIMIT 1;
            """,
            ("tenantId", TenantId),
            ("userId", userId),
            ("membershipType", membershipType.ToWire()),
            ("now", Now));

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);
    }

    /// <summary>Runs a statement against the database of the tests.</summary>
    private static async Task WriteAsync(
        IntegrationTestHost host,
        string statement,
        params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = statement;

        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Searches the index of the test.</summary>
    private static Task<CorrespondenceSearchPage> SearchAsync(
        IntegrationTestHost host,
        string words,
        string userId,
        bool includeRestricted = false,
        CorrespondenceBox? box = null,
        CorrespondenceState? state = null)
    {
        var query = new CorrespondenceSearchQuery
        {
            TenantId = TenantId,
            UserId = userId,
            Words = words,
            Box = box,
            State = state,
            AllowedLevels = CorrespondenceLevelRules.AllowedLevels(includeRestricted),
        };

        return host.Get<ICorrespondenceSearchRepository>()
            .SearchAsync(query, new PageRequest(1, 50), CancellationToken.None);
    }
}
