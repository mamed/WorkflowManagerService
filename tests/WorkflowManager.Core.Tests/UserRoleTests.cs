using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The role grant belongs to a tenant: the same user id and the same role id may exist in
/// more than one tenant, and a grant in one of them says nothing about the other.
/// </summary>
public class UserRoleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_grant_carries_its_tenant()
    {
        var role = UserRole.Create("tenant-1", "user-1", "Workflow.Admin", Now);

        Assert.Equal("tenant-1", role.TenantId);
        Assert.Equal("user-1", role.UserId);
        Assert.Equal("Workflow.Admin", role.RoleId);
        Assert.Equal(Now, role.GrantedAtUtc);
    }

    [Fact]
    public void The_tenant_of_a_grant_is_required()
    {
        Assert.Throws<ArgumentException>(() =>
            UserRole.Create("  ", "user-1", "Workflow.Admin", Now));

        Assert.Throws<ArgumentNullException>(() =>
            UserRole.Create(null!, "user-1", "Workflow.Admin", Now));
    }

    [Fact]
    public void The_user_and_the_role_of_a_grant_are_required()
    {
        Assert.Throws<ArgumentException>(() =>
            UserRole.Create("tenant-1", " ", "Workflow.Admin", Now));

        Assert.Throws<ArgumentException>(() =>
            UserRole.Create("tenant-1", "user-1", " ", Now));
    }

    [Fact]
    public void The_tenant_of_a_restored_grant_is_kept()
    {
        var role = UserRole.Restore("tenant-2", "user-1", "Workflow.Admin", Now);

        Assert.Equal("tenant-2", role.TenantId);
    }
}
