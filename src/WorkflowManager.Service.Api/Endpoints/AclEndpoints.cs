using WorkflowManager.Application.Requests;
using AppSecurity = WorkflowManager.Application.Security;
using WorkflowManager.Client.Contracts.Security;
using CoreSecurity = WorkflowManager.Core.Security;
using WorkflowManager.Service.Api.Endpoints;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The access control lists of the platform.
/// </summary>
public static class AclEndpoints
{
    public static void MapAclEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/acl")
            .WithTags("Access control")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapPut("/", async (
            SaveAccessControlListRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppSecurity.SaveAccessControlListRequest, AppSecurity.SaveAccessControlListResponse>(
                new AppSecurity.SaveAccessControlListRequest
                {
                    Id = request.Id,
                    ResourceType = request.ResourceType,
                    ResourceId = request.ResourceId,
                    TenantId = actor.TenantOf(),
                    Scope = request.Scope.ToCore(),
                    Inheritance = request.Inheritance.ToCore(),
                    ParentAclId = request.ParentAclId,
                    Entries = request.Entries
                        .Select(entry => new AppSecurity.AccessControlEntryRequest
                        {
                            SubjectType = entry.SubjectType.ToCore(),
                            SubjectId = entry.SubjectId,
                            PermissionKey = entry.PermissionKey,
                            Effect = entry.Effect.ToCore(),
                            Precedence = entry.Precedence,
                        })
                        .ToArray(),
                },
                cancellationToken);

            return Results.Ok(new
            {
                AclId = response.AclId,
                EntryCount = response.EntryCount,
            });
        });

        group.MapGet("/{resourceType}/{resourceId}", async (
            string resourceType,
            string resourceId,
            ResourceScope? scope,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            if (scope is null)
            {
                // A parameter that the query does not carry is a binding failure, and a
                // binding failure answers with an empty body. The caller learns the
                // reason from the shape of the error instead.
                throw new ValidationException(
                [
                    new ValidationFailure(nameof(scope), "A scope is required."),
                ]);
            }

            var response = await dispatcher
                .SendAsync<AppSecurity.GetAccessControlScopeChainRequest, AppSecurity.GetAccessControlScopeChainResponse>(
                    new AppSecurity.GetAccessControlScopeChainRequest
                    {
                        ResourceType = resourceType,
                        ResourceId = resourceId,
                        TenantId = actor.TenantOf(),
                        Scope = scope.Value.ToCore(),
                    },
                    cancellationToken);

            return Results.Ok(response.Lists
                .Select(list => new
                {
                    Id = list.Id,
                    ResourceType = list.ResourceType,
                    ResourceId = list.ResourceId,
                    TenantId = list.TenantId,
                    Scope = list.Scope,
                    InheritFromParent = list.InheritFromParent,
                    Entries = list.Entries
                        .Select(entry => new
                        {
                            entry.Id,
                            entry.SubjectType,
                            entry.SubjectId,
                            entry.PermissionKey,
                            entry.Effect,
                            entry.Precedence,
                        })
                        .ToArray(),
                })
                .ToArray());
        });
    }
}
