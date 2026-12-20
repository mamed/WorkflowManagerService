using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Tests;

public class GroupMembershipResolverTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Direct_membership_is_returned()
    {
        var groups = new[] { Group.Create("devs", "tenant-1", "Devs") };
        var memberships = new[] { GroupMember.Create("tenant-1", "devs", "user-1", Now) };

        var effective = GroupMembershipResolver.Expand(groups, memberships, "user-1", "tenant-1");

        Assert.Contains("devs", effective);
    }

    [Fact]
    public void Membership_expands_to_ancestor_groups()
    {
        var groups = new[]
        {
            Group.Create("junior-devs", "tenant-1", "Junior Devs", parentGroupId: "devs"),
            Group.Create("devs", "tenant-1", "Devs", parentGroupId: "engineering"),
            Group.Create("engineering", "tenant-1", "Engineering"),
        };
        var memberships = new[] { GroupMember.Create("tenant-1", "junior-devs", "user-1", Now) };

        var effective = GroupMembershipResolver.Expand(groups, memberships, "user-1", "tenant-1");

        Assert.Contains("junior-devs", effective);
        Assert.Contains("devs", effective);
        Assert.Contains("engineering", effective);
    }

    [Fact]
    public void Memberships_of_other_users_are_excluded()
    {
        var groups = new[] { Group.Create("devs", "tenant-1", "Devs") };
        var memberships = new[] { GroupMember.Create("tenant-1", "devs", "user-2", Now) };

        var effective = GroupMembershipResolver.Expand(groups, memberships, "user-1", "tenant-1");

        Assert.Empty(effective);
    }

    [Fact]
    public void A_cyclic_group_hierarchy_terminates()
    {
        var groups = new[]
        {
            Group.Create("a", "tenant-1", "A", parentGroupId: "b"),
            Group.Create("b", "tenant-1", "B", parentGroupId: "a"),
        };
        var memberships = new[] { GroupMember.Create("tenant-1", "a", "user-1", Now) };

        var effective = GroupMembershipResolver.Expand(groups, memberships, "user-1", "tenant-1");

        Assert.Contains("a", effective);
        Assert.Contains("b", effective);
    }

    [Fact]
    public void A_membership_of_another_tenant_is_excluded()
    {
        // The same group id exists in two tenants: the membership of one of them says
        // nothing about the other.
        var groups = new[]
        {
            Group.Create("devs", "tenant-1", "Devs"),
            Group.Create("devs", "tenant-2", "Devs"),
        };

        var ofFirst = new[] { GroupMember.Create("tenant-1", "devs", "user-1", Now) };
        var ofSecond = new[] { GroupMember.Create("tenant-2", "devs", "user-1", Now) };

        var first = GroupMembershipResolver.Expand(groups, ofFirst, "user-1", "tenant-1");
        var second = GroupMembershipResolver.Expand(groups, ofSecond, "user-1", "tenant-2");

        Assert.Contains("devs", first);
        Assert.Contains("devs", second);

        // The membership of the first tenant grants nothing in the second one.
        var crossed = GroupMembershipResolver.Expand(groups, ofFirst, "user-1", "tenant-2");

        Assert.Empty(crossed);
    }

    [Fact]
    public void The_parent_chain_does_not_leave_the_tenant()
    {
        // The group of the tenant points at a parent that belongs to another tenant: the
        // walk stops there instead of granting a membership across the boundary.
        var groups = new[]
        {
            Group.Create("junior-devs", "tenant-1", "Junior Devs", parentGroupId: "devs"),
            Group.Create("devs", "tenant-2", "Devs"),
        };
        var memberships = new[] { GroupMember.Create("tenant-1", "junior-devs", "user-1", Now) };

        var effective = GroupMembershipResolver.Expand(groups, memberships, "user-1", "tenant-1");

        Assert.Contains("junior-devs", effective);
        Assert.DoesNotContain("devs", effective);
    }

    [Fact]
    public void A_membership_of_a_group_of_another_tenant_is_excluded()
    {
        var groups = new[] { Group.Create("devs", "tenant-2", "Devs") };
        var memberships = new[] { GroupMember.Create("tenant-2", "devs", "user-1", Now) };

        var effective = GroupMembershipResolver.Expand(groups, memberships, "user-1", "tenant-1");

        Assert.Empty(effective);
    }
}
