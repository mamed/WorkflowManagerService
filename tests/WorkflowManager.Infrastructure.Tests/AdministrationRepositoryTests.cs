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
        var repository = host.Get<IAdminUserGroupRepository>();

        var user = User.Create(
            "user-records",
            string.Empty,
            "user-records",
            "user-records@example.gov",
            "The user",
            TenantId);

        await repository.SaveUserAsync(user, CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetUserAsync(TenantId, "user-records", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(RecordVersion.Initial, loaded!.Version);
    }

    [PostgresFact]
    public async Task A_write_with_the_version_of_the_row_succeeds_and_grows_it()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminUserGroupRepository>();

        await WriteUserAsync(host, repository);

        var written = await repository.TryUpdateUserAsync(
            TenantId,
            "user-records",
            RecordVersion.Initial,
            "The new name",
            true,
            CancellationToken.None);

        Assert.True(written);

        var loaded = await repository.GetUserAsync(TenantId, "user-records", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("The new name", loaded!.DisplayName);
        Assert.Equal(RecordVersion.Initial + 1, loaded.Version);
    }

    [PostgresFact]
    public async Task A_write_with_a_version_that_is_not_the_one_of_the_row_changes_nothing()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminUserGroupRepository>();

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

        var loaded = await repository.GetUserAsync(TenantId, "user-records", CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal("The user", loaded!.DisplayName);
        Assert.True(loaded.IsActive);
        Assert.Equal(RecordVersion.Initial, loaded.Version);
    }

    [PostgresFact]
    public async Task A_disabled_user_is_disabled_and_keeps_its_row()
    {
        using var host = new IntegrationTestHost();
        var repository = host.Get<IAdminUserGroupRepository>();

        await WriteUserAsync(host, repository);

        await repository.DisableUserAsync(TenantId, "user-records", CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var loaded = await repository.GetUserAsync(TenantId, "user-records", CancellationToken.None);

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
                new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero)),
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
                new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero)),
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
                new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero)),
            RecordVersion.Initial,
            CancellationToken.None);

        Assert.False(refused);

        var loaded = await repository.GetAsync(TenantId, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(7, loaded!.RetentionAuditYears);
    }

    private static async Task WriteUserAsync(
        IntegrationTestHost host,
        IAdminUserGroupRepository repository)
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
