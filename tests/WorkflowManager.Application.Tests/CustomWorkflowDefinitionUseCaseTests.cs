using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The definitions of the custom workflows (§2.1): the resource a draft is created
/// under, the permission of the approval, and the route that may not publish a draft.
/// </summary>
public class CustomWorkflowDefinitionUseCaseTests
{
    private static void AllowWriting(TestHost host) =>
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowDefinitionWrite,
            resourceType: "WorkflowDefinition",
            resourceId: "definitions");

    private static CreateWorkflowDefinitionRequest ADraft() =>
        new()
        {
            Name = "The custom workflow",
            Activities =
            [
                new WorkflowActivitySpec("Timer", "the wait"),
            ],
            Author = "user-1",
            TenantId = "tenant-1",
        };

    [Fact]
    public async Task A_draft_is_created_under_the_collection_of_the_definitions()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AllowWriting(host);

        var response = await host.Dispatcher.SendAsync<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>(
            ADraft(),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, response.Definition.Id);
        Assert.Equal("draft", response.Definition.Envelope.Status);

        // The key of a draft is its own id: the platform names it.
        Assert.Equal(response.Definition.Id.ToString(), response.Definition.Key);

        // The record of the request names the **collection** of the definitions and not
        // the name of the draft: a name is not an id, and two drafts of a tenant may
        // carry the same name.
        var record = Assert.Single(host.Audit.Events);

        Assert.Equal("definitions", record.ResourceId);
        Assert.DoesNotContain("The custom workflow", record.ResourceId, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_approval_asks_for_the_permission_of_the_approval()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AllowWriting(host);

        var created = await host.Dispatcher.SendAsync<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>(
            ADraft(),
            CancellationToken.None);

        // The author submits the draft for approval: that is a write.
        await host.Dispatcher.SendAsync<PublishWorkflowDefinitionRequest, PublishWorkflowDefinitionResponse>(
            new PublishWorkflowDefinitionRequest
            {
                DefinitionId = created.Definition.Id,
                Actor = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        // The approval is a permission of its own: a caller that may write a draft may
        // not approve one, and the refusal says which permission is missing.
        var refusal = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => host.Dispatcher.SendAsync<PublishWorkflowDefinitionRequest, PublishWorkflowDefinitionResponse>(
                new PublishWorkflowDefinitionRequest
                {
                    DefinitionId = created.Definition.Id,
                    Actor = "user-2",
                    Decision = "approved",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        Assert.Equal(PermissionKey.WorkflowDefinitionApprove.Value, refusal.Permission);
    }

    [Fact]
    public async Task The_route_of_the_versions_of_the_engine_may_not_publish_a_draft()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AllowWriting(host);

        var created = await host.Dispatcher.SendAsync<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>(
            ADraft(),
            CancellationToken.None);

        // The route of the versions of the engine publishes a definition without the
        // four eyes, and it may not publish a draft of a custom workflow behind their
        // back.
        await Assert.ThrowsAsync<DomainConflictException>(
            () => host.Dispatcher.SendAsync<UpdateWorkflowDefinitionRequest, UpdateWorkflowDefinitionResponse>(
                new UpdateWorkflowDefinitionRequest
                {
                    Key = created.Definition.Key,
                    DefinitionPayload = "{\"v\":2}",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        // The draft is still a draft.
        var draft = host.Workflows.Definitions[created.Definition.Id];

        Assert.Equal(WorkflowDefinitionStatus.Draft, draft.Status);
        Assert.False(draft.IsActive);
    }

    [Fact]
    public async Task A_definition_that_carries_both_kinds_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AllowWriting(host);

        // A definition of the engine and a draft of a custom workflow are two kinds of
        // definition, and a request that carries both is a request that says two things
        // at once: the platform does not choose for the caller, and it refuses.
        var refusal = await Assert.ThrowsAsync<ValidationException>(
            () => host.Dispatcher.SendAsync<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>(
                new CreateWorkflowDefinitionRequest
                {
                    Name = "The custom workflow",
                    DefinitionPayload = "{\"v\":1}",
                    Activities =
                    [
                        new WorkflowActivitySpec("Timer", "the wait"),
                    ],
                    Author = "user-1",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        Assert.Contains(refusal.Failures, failure => failure.Field == "definition");
    }

    [Fact]
    public async Task A_draft_that_carries_a_key_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        AllowWriting(host);

        // The key of a draft is the id the platform gives it, and a key that is sent
        // with the activities is ignored — and a caller never learns that it was, so the
        // request is refused instead.
        var refusal = await Assert.ThrowsAsync<ValidationException>(
            () => host.Dispatcher.SendAsync<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>(
                new CreateWorkflowDefinitionRequest
                {
                    Key = "the-key",
                    Name = "The custom workflow",
                    Activities =
                    [
                        new WorkflowActivitySpec("Timer", "the wait"),
                    ],
                    Author = "user-1",
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        Assert.Contains(refusal.Failures, failure => failure.Field == nameof(CreateWorkflowDefinitionRequest.Key));
    }

}
