using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WorkflowManager.Client.Contracts.Security;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The access control lists of the platform: the editor of the tenant.
/// </summary>
public class AccessControlApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public AccessControlApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task An_access_control_list_is_saved_and_read_back()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        var saved = await client.PutAsJsonAsync("/api/v1/acl", new
        {
            resourceType = "WorkflowInstance",
            resourceId = "instance-1",
            scope = (int)ResourceScope.WorkflowInstance,
            inheritance = (int)InheritanceMode.Hierarchical,
            entries = new[]
            {
                new
                {
                    subjectType = (int)SubjectType.User,
                    subjectId = "user-2",
                    permissionKey = "Workflow.Instance.Read",
                    effect = (int)AclEffect.Allow,
                    precedence = 0,
                },
            },
        });

        var savedBody = await saved.Content.ReadAsStringAsync();

        Assert.True(
            saved.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)saved.StatusCode}: {savedBody}");

        var chainResponse = await client.GetAsync("/api/v1/acl/WorkflowInstance/instance-1?scope=2");
        var chainBody = await chainResponse.Content.ReadAsStringAsync();

        Assert.True(
            chainResponse.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)chainResponse.StatusCode}: {chainBody}");

        var chain = JsonSerializer.Deserialize<JsonElement>(chainBody);

        var list = chain.EnumerateArray()
            .Single(item => item.GetProperty("resourceId").GetString() == "instance-1");

        Assert.Equal("WorkflowInstance", list.GetProperty("resourceType").GetString());

        var entry = list.GetProperty("entries").EnumerateArray().Single();

        Assert.Equal("user-2", entry.GetProperty("subjectId").GetString());
        Assert.Equal("Workflow.Instance.Read", entry.GetProperty("permissionKey").GetString());
        Assert.Equal((int)AclEffect.Allow, entry.GetProperty("effect").GetInt32());
    }

    [PostgresFact]
    public async Task A_list_that_is_saved_twice_holds_exactly_what_was_sent()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        // The list is saved twice with the same entry: the list holds one entry, not two.
        foreach (var attempt in new[] { 1, 2 })
        {
            var saved = await client.PutAsJsonAsync("/api/v1/acl", new
            {
                resourceType = "WorkflowInstance",
                resourceId = "instance-1",
                scope = (int)ResourceScope.WorkflowInstance,
                inheritance = (int)InheritanceMode.Hierarchical,
                entries = new[]
                {
                    new
                    {
                        subjectType = (int)SubjectType.User,
                        subjectId = "user-2",
                        permissionKey = "Workflow.Instance.Read",
                        effect = (int)AclEffect.Allow,
                        precedence = 0,
                    },
                },
            });

            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        var chain = await client.GetAsync("/api/v1/acl/WorkflowInstance/instance-1?scope=2");

        var list = JsonSerializer.Deserialize<JsonElement>(await chain.Content.ReadAsStringAsync())
            .EnumerateArray()
            .Single(item => item.GetProperty("resourceId").GetString() == "instance-1");

        var entries = list.GetProperty("entries").EnumerateArray().ToArray();

        Assert.Single(entries);
        Assert.Equal("user-2", entries[0].GetProperty("subjectId").GetString());
    }

    [PostgresFact]
    public async Task An_entry_that_is_removed_from_a_list_is_gone()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        var withTwo = await client.PutAsJsonAsync("/api/v1/acl", new
        {
            resourceType = "WorkflowInstance",
            resourceId = "instance-1",
            scope = (int)ResourceScope.WorkflowInstance,
            inheritance = (int)InheritanceMode.Hierarchical,
            entries = new[]
            {
                new
                {
                    subjectType = (int)SubjectType.User,
                    subjectId = "user-2",
                    permissionKey = "Workflow.Instance.Read",
                    effect = (int)AclEffect.Allow,
                    precedence = 0,
                },
                new
                {
                    subjectType = (int)SubjectType.User,
                    subjectId = "user-3",
                    permissionKey = "Workflow.Instance.Read",
                    effect = (int)AclEffect.Allow,
                    precedence = 0,
                },
            },
        });

        Assert.Equal(HttpStatusCode.OK, withTwo.StatusCode);

        // The second entry is taken out of the list.
        var withOne = await client.PutAsJsonAsync("/api/v1/acl", new
        {
            resourceType = "WorkflowInstance",
            resourceId = "instance-1",
            scope = (int)ResourceScope.WorkflowInstance,
            inheritance = (int)InheritanceMode.Hierarchical,
            entries = new[]
            {
                new
                {
                    subjectType = (int)SubjectType.User,
                    subjectId = "user-2",
                    permissionKey = "Workflow.Instance.Read",
                    effect = (int)AclEffect.Allow,
                    precedence = 0,
                },
            },
        });

        Assert.Equal(HttpStatusCode.OK, withOne.StatusCode);

        var chain = await client.GetAsync("/api/v1/acl/WorkflowInstance/instance-1?scope=2");

        var list = JsonSerializer.Deserialize<JsonElement>(await chain.Content.ReadAsStringAsync())
            .EnumerateArray()
            .Single(item => item.GetProperty("resourceId").GetString() == "instance-1");

        var entries = list.GetProperty("entries").EnumerateArray().ToArray();

        Assert.Single(entries);
        Assert.Equal("user-2", entries[0].GetProperty("subjectId").GetString());
    }

    [PostgresFact]
    public async Task A_caller_without_the_permission_cannot_write_a_list()
    {
        using var client = _factory.CreateAuthenticatedClient();

        // The caller may read the definitions of the tenant, but not change the access
        // control of it.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var response = await client.PutAsJsonAsync("/api/v1/acl", new
        {
            resourceType = "WorkflowInstance",
            resourceId = "instance-1",
            scope = (int)ResourceScope.WorkflowInstance,
            inheritance = (int)InheritanceMode.Hierarchical,
            entries = new[]
            {
                new
                {
                    subjectType = (int)SubjectType.User,
                    subjectId = "user-2",
                    permissionKey = "Workflow.Instance.Read",
                    effect = (int)AclEffect.Allow,
                    precedence = 0,
                },
            },
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // Nothing was written for the resource.
        var lists = _factory.Query(
            """select "ResourceId" from workflow_mgr.acls where "ResourceType" = 'WorkflowInstance';""");

        Assert.Empty(lists);
    }

    [PostgresFact]
    public async Task A_deny_overrides_an_allow_of_the_same_chain()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");

        // The tenant allows the user to read the definitions, and the list of the
        // definitions denies it. The deny wins, whatever the order is.
        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Read");

        var saved = await client.PutAsJsonAsync("/api/v1/acl", new
        {
            resourceType = "WorkflowDefinition",
            resourceId = "definitions",
            scope = (int)ResourceScope.WorkflowDefinition,
            inheritance = (int)InheritanceMode.Hierarchical,
            entries = new[]
            {
                new
                {
                    subjectType = (int)SubjectType.User,
                    subjectId = "user-1",
                    permissionKey = "Workflow.Definition.Read",
                    effect = (int)AclEffect.Deny,
                    precedence = 0,
                },
            },
        });

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var response = await client.GetAsync("/api/v1/workflow-definitions");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_list_that_does_not_inherit_stands_alone()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Acl.Manage");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        // The list of the instance does not inherit, so the tenant's permission does not
        // reach it: the scope of the list stands alone.
        var saved = await client.PutAsJsonAsync("/api/v1/acl", new
        {
            resourceType = "WorkflowInstance",
            resourceId = "instance-1",
            scope = (int)ResourceScope.WorkflowInstance,
            inheritance = (int)InheritanceMode.Explicit,
            entries = new[]
            {
                new
                {
                    subjectType = (int)SubjectType.User,
                    subjectId = "user-2",
                    permissionKey = "Workflow.Instance.Read",
                    effect = (int)AclEffect.Allow,
                    precedence = 0,
                },
            },
        });

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        // The list of the instance stands alone now: the tenant's permission does not
        // reach it, and the caller of the tenant may not read the chain of the instance
        // any more.
        var chain = await client.GetAsync("/api/v1/acl/WorkflowInstance/instance-1?scope=2");

        Assert.Equal(HttpStatusCode.Forbidden, chain.StatusCode);
    }
}
