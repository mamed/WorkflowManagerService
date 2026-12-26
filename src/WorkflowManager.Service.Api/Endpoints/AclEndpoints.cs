using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Administration;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Service.Api.Endpoints;
using WorkflowManager.Service.Api.Hosting;
using AppSecurity = WorkflowManager.Application.Security;
using CoreSecurity = WorkflowManager.Core.Security;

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

        // The editor of the permissions of the deny-overrides: the list of the rules of
        // the tenant, the addition of a rule and the removal of a rule.
        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<
                AppSecurity.ListAdminAclEntriesRequest,
                AppSecurity.ListAdminAclEntriesResponse>(
                new AppSecurity.ListAdminAclEntriesRequest
                {
                    TenantId = actor.TenantOf(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new AdminAclEntryPageDto(
                response.Items.Select(ToEntryDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        group.MapPost("/", async (
            AdminAclEntryCreateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<
                AppSecurity.AddAdminAclEntryRequest,
                AppSecurity.AddAdminAclEntryResponse>(
                new AppSecurity.AddAdminAclEntryRequest
                {
                    TenantId = actor.TenantOf(),
                    Key = request.Key,
                    Effect = request.Effect == "deny" ? CoreSecurity.AclEffect.Deny : CoreSecurity.AclEffect.Allow,
                    SubjectType = request.SubjectType switch
                    {
                        "group" => CoreSecurity.SubjectType.Group,
                        "role" => CoreSecurity.SubjectType.SystemRole,
                        _ => CoreSecurity.SubjectType.User,
                    },
                    SubjectId = request.SubjectId,
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/acl/{response.Entry.Id}",
                ToEntryDto(response.Entry));
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // The removal of a rule. The contract names the id of the rule "acl_id"; it is
        // the id of the rule, because the rules are what the list of the permissions
        // returns. The rule has to be one of the list of the tenant: a rule of the list
        // of a resource belongs to the editor of that resource.
        group.MapDelete("/{aclId:guid}", async (
            Guid aclId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync<
                AppSecurity.DeleteAdminAclEntryRequest,
                AppSecurity.DeleteAdminAclEntryResponse>(
                new AppSecurity.DeleteAdminAclEntryRequest
                {
                    TenantId = actor.TenantOf(),
                    EntryId = aclId,
                },
                cancellationToken);

            return Results.NoContent();
        })
            .RequireAuthorization(AdminPortalPolicy.Name);
    }

    /// <summary>
    /// Whether another page follows this one.
    /// </summary>
    private static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;

    /// <summary>
    /// The rule, with the identity of the list it belongs to.
    /// </summary>
    private static AdminAclEntryDto ToEntryDto(AppSecurity.AdminAclEntryView entry) =>
        new(
            entry.Id,
            entry.Key,
            entry.Effect == CoreSecurity.AclEffect.Deny ? "deny" : "allow",
            entry.SubjectType == CoreSecurity.SubjectType.Group ? "group"
                : entry.SubjectType == CoreSecurity.SubjectType.SystemRole ? "role" : "user",
            entry.SubjectId,
            entry.AclId,
            entry.Scope.ToString(),
            entry.Inheritance.ToString());
}
