using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The projection of the HR/AD directory: the people of the tenant and the units they
/// belong to.
/// </summary>
/// <remarks>
/// The projection is read-only for a caller, so the tests here write it the way the
/// platform does: through the writer of the directory, and never through a query that
/// changes it.
/// </remarks>
public class DirectoryProjectionTests : IAsyncLifetime
{
    private static readonly Guid Unit = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly Guid ChildUnit = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        PostgresDatabase.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_person_of_the_directory_is_read_back()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, DirectoryUser.Create(
            "tenant-1",
            "user-1",
            "Amina Khalil",
            "amina@example.test",
            Unit,
            "The Registry",
            "manager-1",
            "Registrar"));

        var users = await host.Get<IDirectoryReader>().ListUsersAsync(
            new DirectoryUserQuery("tenant-1"),
            new PageRequest(1, 10),
            CancellationToken.None);

        var user = Assert.Single(users);

        Assert.Equal("user-1", user.Id);
        Assert.Equal("Amina Khalil", user.DisplayName);
        Assert.Equal("amina@example.test", user.Email);
        Assert.Equal(Unit, user.OrgUnitId);
        Assert.Equal("The Registry", user.OrgUnitName);
        Assert.Equal("Registrar", user.JobTitle);
        Assert.True(user.IsActive);
    }

    [PostgresFact]
    public async Task The_manager_of_a_person_is_carried_and_its_absence_is_not_a_fault()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, DirectoryUser.Create(
            "tenant-1",
            "user-with-a-manager",
            "With A Manager",
            "manager@example.test",
            managerOf: "manager-1"));

        await WriteAsync(host, DirectoryUser.Create(
            "tenant-1",
            "user-without-a-manager",
            "Without A Manager",
            "no-manager@example.test"));

        var users = await host.Get<IDirectoryReader>().ListUsersAsync(
            new DirectoryUserQuery("tenant-1"),
            new PageRequest(1, 10),
            CancellationToken.None);

        var withManager = users.Single(user => user.Id == "user-with-a-manager");
        var withoutManager = users.Single(user => user.Id == "user-without-a-manager");

        Assert.Equal("manager-1", withManager.ManagerOf);

        // The absence of a manager is the fact that blocks the operation that sends a
        // correspondence to the manager of its recipient, and it is not an error of the
        // projection.
        Assert.Null(withoutManager.ManagerOf);
    }

    [PostgresFact]
    public async Task A_person_of_another_tenant_is_never_in_the_page()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, DirectoryUser.Create("tenant-1", "user-1", "Of The First", "first@example.test"));
        await WriteAsync(host, DirectoryUser.Create("tenant-2", "user-1", "Of The Second", "second@example.test"));

        var users = await host.Get<IDirectoryReader>().ListUsersAsync(
            new DirectoryUserQuery("tenant-1"),
            new PageRequest(1, 10),
            CancellationToken.None);

        var user = Assert.Single(users);

        Assert.Equal("Of The First", user.DisplayName);
    }

    [PostgresFact]
    public async Task A_person_who_left_the_organisation_is_not_offered_unless_it_is_asked_for()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, DirectoryUser.Create("tenant-1", "user-1", "Still Here", "here@example.test"));
        await WriteAsync(host, DirectoryUser.Create("tenant-1", "user-2", "Gone", "gone@example.test", isActive: false));

        var reader = host.Get<IDirectoryReader>();

        var active = await reader.ListUsersAsync(
            new DirectoryUserQuery("tenant-1"),
            new PageRequest(1, 10),
            CancellationToken.None);

        Assert.Equal("Still Here", Assert.Single(active).DisplayName);

        var everyone = await reader.ListUsersAsync(
            new DirectoryUserQuery("tenant-1", IncludeInactive: true),
            new PageRequest(1, 10),
            CancellationToken.None);

        Assert.Equal(2, everyone.Count);
    }

    [PostgresFact]
    public async Task The_search_matches_the_name_and_the_mail_of_the_person()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, DirectoryUser.Create("tenant-1", "user-1", "Amina Khalil", "amina@example.test"));
        await WriteAsync(host, DirectoryUser.Create("tenant-1", "user-2", "Omar Saeed", "omar@example.test"));

        var reader = host.Get<IDirectoryReader>();

        var byName = await reader.ListUsersAsync(
            new DirectoryUserQuery("tenant-1", Search: "khali"),
            new PageRequest(1, 10),
            CancellationToken.None);

        Assert.Equal("Amina Khalil", Assert.Single(byName).DisplayName);

        var byMail = await reader.ListUsersAsync(
            new DirectoryUserQuery("tenant-1", Search: "OMAR@EXAMPLE"),
            new PageRequest(1, 10),
            CancellationToken.None);

        Assert.Equal("Omar Saeed", Assert.Single(byMail).DisplayName);
    }

    [PostgresFact]
    public async Task The_page_holds_the_members_of_the_unit_that_is_asked_for()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, DirectoryUser.Create("tenant-1", "user-1", "Of The Unit", "unit@example.test", Unit));
        await WriteAsync(host, DirectoryUser.Create("tenant-1", "user-2", "Of Another", "other@example.test", ChildUnit));

        var users = await host.Get<IDirectoryReader>().ListUsersAsync(
            new DirectoryUserQuery("tenant-1", OrgUnitId: Unit),
            new PageRequest(1, 10),
            CancellationToken.None);

        Assert.Equal("Of The Unit", Assert.Single(users).DisplayName);
    }

    [PostgresFact]
    public async Task The_page_is_a_page_and_the_count_is_the_count_of_all_of_them()
    {
        using var host = new IntegrationTestHost();

        for (var index = 1; index <= 5; index++)
        {
            await WriteAsync(host, DirectoryUser.Create(
                "tenant-1",
                $"user-{index}",
                $"Person {index}",
                $"person{index}@example.test"));
        }

        var reader = host.Get<IDirectoryReader>();

        var page = await reader.ListUsersAsync(
            new DirectoryUserQuery("tenant-1"),
            new PageRequest(2, 2),
            CancellationToken.None);

        var total = await reader.CountUsersAsync(new DirectoryUserQuery("tenant-1"), CancellationToken.None);

        Assert.Equal(2, page.Count);
        Assert.Equal("Person 3", page[0].DisplayName);
        Assert.Equal("Person 4", page[1].DisplayName);
        Assert.Equal(5, total);
    }

    [PostgresFact]
    public async Task A_unit_of_the_directory_is_read_back_with_its_place_in_the_tree()
    {
        using var host = new IntegrationTestHost();

        await WriteUnitAsync(host, DirectoryOrgUnit.Create("tenant-1", Unit, "The Registry", nameAr: "السجل"));
        await WriteUnitAsync(host, DirectoryOrgUnit.Create("tenant-1", ChildUnit, "The Desk", Unit, "المكتب"));

        var reader = host.Get<IDirectoryReader>();

        var units = await reader.ListOrgUnitsAsync(
            new DirectoryOrgUnitQuery("tenant-1"),
            new PageRequest(1, 10),
            CancellationToken.None);

        Assert.Equal(2, units.Count);

        var registry = units.Single(unit => unit.Id == Unit);

        Assert.Equal("The Registry", registry.Name);
        Assert.Equal("السجل", registry.NameAr);

        // A root unit reports to nobody.
        Assert.Null(registry.ParentOrgUnitId);

        // The children of a unit are the units that report to it.
        var children = await reader.ListOrgUnitsAsync(
            new DirectoryOrgUnitQuery("tenant-1", ParentOrgUnitId: Unit),
            new PageRequest(1, 10),
            CancellationToken.None);

        Assert.Equal("The Desk", Assert.Single(children).Name);
    }

    [PostgresFact]
    public async Task A_refresh_replaces_what_was_written_before()
    {
        using var host = new IntegrationTestHost();

        await WriteAsync(host, DirectoryUser.Create(
            "tenant-1",
            "user-1",
            "The Old Name",
            "old@example.test",
            managerOf: "manager-1"));

        await WriteAsync(host, DirectoryUser.Create(
            "tenant-1",
            "user-1",
            "The New Name",
            "new@example.test"));

        var users = await host.Get<IDirectoryReader>().ListUsersAsync(
            new DirectoryUserQuery("tenant-1"),
            new PageRequest(1, 10),
            CancellationToken.None);

        var user = Assert.Single(users);

        Assert.Equal("The New Name", user.DisplayName);
        Assert.Equal("new@example.test", user.Email);

        // The projection holds what the provider told the last time, and not a mixture.
        Assert.Null(user.ManagerOf);
    }

    private static async Task WriteAsync(IntegrationTestHost host, DirectoryUser user)
    {
        await host.Get<IDirectoryWriter>().RefreshUserAsync(user, CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);
    }

    private static async Task WriteUnitAsync(IntegrationTestHost host, DirectoryOrgUnit orgUnit)
    {
        await host.Get<IDirectoryWriter>().RefreshOrgUnitAsync(orgUnit, CancellationToken.None);

        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);
    }
}
