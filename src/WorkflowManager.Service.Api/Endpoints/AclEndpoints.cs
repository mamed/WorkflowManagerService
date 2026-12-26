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
/// <remarks>
/// The group holds **two** resources and each of them has its own path: the list of the
/// **tenant** — the rules of the permissions of the deny-overrides — is at the root of
/// the group, and the list of **one resource** is at the path of that resource. A route
/// that names one resource and a route that names another may not share a path, or a
/// caller that reads the list of the tenant and writes it back would replace a list it
/// never read.
/// <para>
/// The two writes of the list of the tenant are two different writes, and the difference
/// matters to a caller that retries.
/// </para>
/// <para>
/// <c>PUT /api/v1/acl/{resourceType}/{resourceId}</c> publishes the **whole** list of
/// one resource: the entries of the body are the entries of the list, and an entry that
/// the body does not carry is an entry of the list no more. It is a replacement, and the
/// replacement of the list of a resource is the write of the resource itself. It is the
/// write of the editor of the resource, and it is the twin of the read of the same
/// list.
/// </para>
/// <para>
/// <c>POST /api/v1/acl</c> adds **one** rule to the list of the tenant — the editor of
/// the permissions of the deny-overrides. It is an addition and not a replacement, and
/// it is a route of the administration that the frozen contract does not declare: the
/// amendment <c>A-13</c> writes it down for the owner of the plan.
/// </para>
/// <para>
/// Neither of the two reads a key of a write. The store of the replay is the one of the
/// backend-for-frontend (D37): the backend-for-frontend sends the key of the write and
/// keeps the answer of the first one, so a call that is tried again is answered with
/// the answer it got the first time. The platform does not keep that store and does not
/// consume the key: it is the boundary of the browser that owns the retry.
/// </para>
/// </remarks>
public static class AclEndpoints
{
    public static void MapAclEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/acl")
            .WithTags("Access control")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        // The publication of the whole list of one resource: the body holds every entry
        // of the list, and an entry that the body does not carry is gone. The write
        // carries no key of a write — the store of the replay is the one of the
        // backend-for-frontend (D37).
        //
        // The list of the resource is at the path of the resource, and it is the twin of
        // the read of the same list: the root of the group belongs to the list of the
        // tenant, and a write of one resource may not sit on the path of another.
        group.MapPut("/{resourceType}/{resourceId}", async (
            string resourceType,
            string resourceId,
            SaveAccessControlListRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppSecurity.SaveAccessControlListRequest, AppSecurity.SaveAccessControlListResponse>(
                new AppSecurity.SaveAccessControlListRequest
                {
                    Id = request.Id,
                    // The path names the resource: the body of the request repeats it,
                    // because the caller of the client fills one request, and the path is
                    // the one that counts.
                    ResourceType = resourceType,
                    ResourceId = resourceId,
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
                EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // The addition of one rule to the list of the tenant. It is a route that the
        // frozen contract does not declare: the amendment A-13 writes it down for the
        // owner of the plan. The write carries no key of a write — the store of the
        // replay is the one of the backend-for-frontend (D37).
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
                    Effect = AdminInputs.ParseEffect(request.Effect),
                    SubjectType = AdminInputs.ParseSubjectType(request.SubjectType),
                    SubjectId = request.SubjectId,
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/acl/{response.Entry.Id}",
                ToEntryDto(response.Entry));
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // The removal of a rule. The contract names the id of the rule "acl_id", and it
        // is the id of the **rule**: the rules are what the list of the permissions
        // returns, and the id of the list a rule belongs to is the field "list_id" of
        // the rule itself. The rule has to be one of the list of the tenant: a rule of
        // the list of a resource belongs to the editor of that resource.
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
            entry.Scope.ToString().ToLowerInvariant(),
            entry.Inheritance.ToString().ToLowerInvariant());
}
