using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The records of the administration of a tenant, against the real PostgreSQL: the
/// version of the record and the compare-and-set of the write.
/// </summary>
public class AdministrationRepositoryTests : IAsyncLifetime
{
    private const string TenantId = "tenant-records";

    /// <summary>
    /// The database starts empty for every test. The reset happens here and not in the
    /// constructor: the instances of the test class are created before the tests run, so a
    /// reset in the constructor would empty the tables of a test that is still running.
    /// </summary>
    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        PostgresDatabase.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_user_of_the_tenant_is_written_with_a_version()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminRecordRepository>();
        var reader = host.Get<IAdminSubjectRepository>();

        var user = User.Create(
            "user-records",
            string.Empty,
            "user-records",
            "user-records@example.gov",
            "The user",
            TenantId);

        await repository.SaveUserAsync(user, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await reader.GetUserAsync(TenantId, "user-records", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(RecordVersion.Initial, loaded!.Version);
    }

    [PostgresFact]
    public async Task A_write_with_the_version_of_the_row_succeeds_and_grows_it()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminRecordRepository>();
        var reader = host.Get<IAdminSubjectRepository>();

        await WriteUserAsync(host, repository);

        var written = await repository.TryUpdateUserAsync(
            TenantId,
            "user-records",
            RecordVersion.Initial,
            "The new name",
            true,
            CancellationToken.None);

        Assert.True(written);

        var loaded = await reader.GetUserAsync(TenantId, "user-records", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("The new name", loaded!.DisplayName);
        Assert.Equal(RecordVersion.Initial + 1, loaded.Version);
    }

    [PostgresFact]
    public async Task The_row_that_the_scope_holds_is_the_row_the_write_changed()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminRecordRepository>();

        await WriteUserAsync(host, repository);

        // The row is read with the tracker of the scope, so the scope holds it.
        var tracked = await host.Context.Users.FirstAsync(
            user => user.TenantId == TenantId && user.UserId == "user-records");

        await repository.TryUpdateUserAsync(
            TenantId,
            "user-records",
            RecordVersion.Initial,
            "The new name",
            false,
            CancellationToken.None);

        // The write is one statement, and the statement does not go through the tracker:
        // the row the scope holds is the row the write changed, and not the row of
        // before the write.
        Assert.Equal("The new name", tracked.DisplayName);
        Assert.False(tracked.IsActive);
        Assert.Equal(RecordVersion.Initial + 1, tracked.Version);
    }

    [PostgresFact]
    public async Task A_write_with_a_version_that_is_not_the_one_of_the_row_changes_nothing()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminRecordRepository>();
        var reader = host.Get<IAdminSubjectRepository>();

        await WriteUserAsync(host, repository);

        // The version is in the statement itself: a write that lost the race against
        // another one changes no row.
        var written = await repository.TryUpdateUserAsync(
            TenantId,
            "user-records",
            RecordVersion.Initial + 7,
            "The new name",
            false,
            CancellationToken.None);

        Assert.False(written);

        var loaded = await reader.GetUserAsync(TenantId, "user-records", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("The user", loaded!.DisplayName);
        Assert.True(loaded.IsActive);
        Assert.Equal(RecordVersion.Initial, loaded.Version);
    }

    [PostgresFact]
    public async Task A_disabled_user_is_disabled_and_keeps_its_row()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminRecordRepository>();
        var reader = host.Get<IAdminSubjectRepository>();

        await WriteUserAsync(host, repository);

        await repository.DisableUserAsync(TenantId, "user-records", CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await reader.GetUserAsync(TenantId, "user-records", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.False(loaded!.IsActive);
        Assert.Equal(RecordVersion.Initial + 1, loaded.Version);
    }

    [PostgresFact]
    public async Task The_rules_of_the_list_of_the_tenant_are_the_rules_of_that_list()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminAclRepository>();

        var added = await repository.AddTenantEntryAsync(
            TenantId,
            AccessControlEntry.Create(
                SubjectType.User,
                "user-records",
                PermissionKey.WorkflowAdminManage,
                AclEffect.Allow),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var listed = await repository.ListTenantEntriesAsync(
            TenantId,
            new PageRequest(1, 50),
            CancellationToken.None);

        var entry = Assert.Single(listed);

        Assert.Equal(added.Entry.Id, entry.Entry.Id);
        Assert.Equal(ResourceScope.Tenant, entry.Scope);
        Assert.Equal(InheritanceMode.Explicit, entry.Inheritance);
        Assert.Equal(1, await repository.CountTenantEntriesAsync(TenantId, CancellationToken.None));
    }

    [PostgresFact]
    public async Task A_rule_of_another_list_is_not_the_callers_to_remove()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminAclRepository>();

        // The list of a resource, published as a whole by the editor of that resource.
        var list = AccessControlList.Create(
            "WorkflowInstance",
            "instance-records",
            TenantId,
            ResourceScope.WorkflowInstance);

        list.AddEntry(AccessControlEntry.Create(
            SubjectType.User,
            "user-records",
            PermissionKey.WorkflowAdminManage,
            AclEffect.Allow));

        await host.Get<IAclRepository>().SaveAsync(list, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var outcome = await repository.RemoveTenantEntryAsync(
            TenantId,
            list.Entries[0].Id,
            CancellationToken.None);

        // The rule is there, and it belongs to another list: the editor of that list owns
        // it.
        Assert.Equal(AclEntryRemoval.ForeignList, outcome);
    }

    [PostgresFact]
    public async Task The_settings_of_the_tenant_are_written_with_a_version()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ISystemSettingsRepository>();

        var written = await repository.TrySaveAsync(
            SystemSettings.Create(
                TenantId,
                7,
                SystemSettings.DefaultRetentionExportsDays,
                SystemSettings.DefaultRetentionQuarantineDays,
                "Africa/Cairo",
                "user-records",
                new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
                RecordVersion.Initial),
            RecordVersion.Initial,
            CancellationToken.None);

        Assert.True(written);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetAsync(TenantId, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(7, loaded!.RetentionAuditYears);
        Assert.Equal(RecordVersion.Initial + 1, loaded.Version);
    }

    [PostgresFact]
    public async Task A_write_of_the_settings_with_a_version_that_is_not_the_one_of_the_row_changes_nothing()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ISystemSettingsRepository>();

        await repository.TrySaveAsync(
            SystemSettings.Create(
                TenantId,
                7,
                SystemSettings.DefaultRetentionExportsDays,
                SystemSettings.DefaultRetentionQuarantineDays,
                "Africa/Cairo",
                "user-records",
                new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
                RecordVersion.Initial),
            RecordVersion.Initial,
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var refused = await repository.TrySaveAsync(
            SystemSettings.Create(
                TenantId,
                9,
                SystemSettings.DefaultRetentionExportsDays,
                SystemSettings.DefaultRetentionQuarantineDays,
                "Africa/Cairo",
                "user-records",
                new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
                RecordVersion.Initial),
            RecordVersion.Initial,
            CancellationToken.None);

        Assert.False(refused);

        var loaded = await repository.GetAsync(TenantId, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(7, loaded!.RetentionAuditYears);
    }

    [PostgresFact]
    public async Task The_mixed_list_of_the_users_and_the_groups_is_one_paged_list()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminRecordRepository>();
        var subjects = host.Get<IAdminSubjectRepository>();

        // Two users and five groups: the list of the administration is one list, and the
        // pages walk it — the second page does not carry the first groups again.
        await repository.SaveUserAsync(
            User.Create("user-a", string.Empty, "user-a", "a@example.gov", "A", TenantId),
            CancellationToken.None);

        await repository.SaveUserAsync(
            User.Create("user-b", string.Empty, "user-b", "b@example.gov", "B", TenantId),
            CancellationToken.None);

        for (var index = 1; index <= 5; index++)
        {
            await repository.SaveGroupAsync(
                Group.Create($"group-{index}", TenantId, $"Group {index}"),
                CancellationToken.None);
        }

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var seen = new List<string>();

        for (var page = 1; page <= 4; page++)
        {
            var records = await subjects.ListSubjectsPageAsync(
                TenantId,
                new PageRequest(page, 2),
                CancellationToken.None);

            seen.AddRange(records.Select(record => record.Id));
        }

        // Every record of the list is there, once, and none is lost.
        Assert.Equal(7, seen.Count);
        Assert.Equal(7, seen.Distinct().Count());
        Assert.Equal(7, await subjects.CountSubjectsAsync(TenantId, CancellationToken.None));

        // The order is one: the users first, then the groups.
        Assert.Equal("user-a", seen[0]);
        Assert.Equal("user-b", seen[1]);
        Assert.Equal("group-1", seen[2]);
        Assert.Equal("group-5", seen[6]);
    }

    [PostgresFact]
    public async Task A_role_that_the_request_took_away_is_not_in_the_answer()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminRecordRepository>();
        var reader = host.Get<IAdminSubjectRepository>();

        await repository.SaveUserAsync(
            User.Create("user-a", string.Empty, "user-a", "a@example.gov", "A", TenantId),
            CancellationToken.None);

        await repository.ReplaceUserRolesAsync(
            TenantId,
            "user-a",
            [RoleName.Administrator],
            new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        // The role is taken away in the same unit of work: the row is marked for the
        // removal and it stays tracked until the commit.
        await repository.ReplaceUserRolesAsync(
            TenantId,
            "user-a",
            [],
            new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var roles = await reader.ListUserRolesAsync(TenantId, ["user-a"], CancellationToken.None);

        // The answer of the request does not show what the request removed.
        Assert.Empty(roles);
    }

    [PostgresFact]
    public async Task Two_writes_of_the_settings_of_a_tenant_that_never_wrote_them_do_not_both_create_the_row()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ISystemSettingsRepository>();

        var settings = SystemSettings.Create(
            TenantId,
            7,
            SystemSettings.DefaultRetentionExportsDays,
            SystemSettings.DefaultRetentionQuarantineDays,
            "Africa/Cairo",
            "user-records",
            new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
            RecordVersion.Initial);

        // The first write creates the row of a tenant that never wrote its settings.
        Assert.True(await repository.TrySaveAsync(
            settings,
            RecordVersion.Initial,
            CancellationToken.None));

        // The second write of the same tenant at the same version writes no row: the
        // insert is one statement, and it creates the row only when it is not there.
        Assert.False(await repository.TrySaveAsync(
            settings,
            RecordVersion.Initial,
            CancellationToken.None));

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetAsync(TenantId, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(RecordVersion.Initial + 1, loaded!.Version);
    }

    [PostgresFact]
    public async Task A_write_of_the_settings_with_a_version_that_is_not_the_initial_one_creates_no_row()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<ISystemSettingsRepository>();

        var settings = SystemSettings.Create(
            TenantId,
            7,
            SystemSettings.DefaultRetentionExportsDays,
            SystemSettings.DefaultRetentionQuarantineDays,
            "Africa/Cairo",
            "user-records",
            new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero),
            RecordVersion.Initial);

        // The tenant never wrote its settings, and the caller sent a version that names
        // no row: the write is refused and no row is created.
        Assert.False(await repository.TrySaveAsync(
            settings,
            RecordVersion.Initial + 98,
            CancellationToken.None));

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        Assert.Null(await repository.GetAsync(TenantId, CancellationToken.None));
    }

    private static async Task WriteUserAsync(
        IntegrationTestHost host,
        IAdminRecordRepository repository)
    {
        await repository.SaveUserAsync(
            User.Create(
                "user-records",
                string.Empty,
                "user-records",
                "user-records@example.gov",
                "The user",
                TenantId),
            CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);
    }
}
