using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Client.Contracts.Administration;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Security;
using WorkflowManager.Service.Api.Endpoints;
using WorkflowManager.Service.Api.Hosting;
using AppSecurity = WorkflowManager.Application.Security;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The users and groups of the platform.
/// </summary>
public static class UserGroupEndpoints
{
    public static void MapUserGroupEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/users-groups")
            .WithTags("Users and groups")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        // The identity of the caller is written into the platform's own records, so the
        // access control entries of the tenant can refer to it.
        group.MapPost("/sync", async (
            HttpContext context,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            OidcIdentityMapper mapper,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<SyncUserIdentityRequest, SyncUserIdentityResponse>(
                new SyncUserIdentityRequest
                {
                    UserId = actor.UserOf(),
                    ExternalSubjectId = actor.UserOf(),
                    Username = mapper.MapUser(context.User, actor.TenantOf()).Username,
                    Email = mapper.MapUser(context.User, actor.TenantOf()).Email,
                    DisplayName = mapper.MapUser(context.User, actor.TenantOf()).DisplayName,
                    TenantId = actor.TenantOf(),
                    GroupIds = mapper.MapGroupIds(context.User),
                    RoleIds = mapper.MapRoleIds(context.User),
                    OrgUnitId = mapper.MapOrgUnitId(context.User),
                    OrgUnitName = mapper.MapOrgUnitName(context.User),
                    OrgUnitNameAr = mapper.MapOrgUnitNameAr(context.User),
                    ParentOrgUnitId = mapper.MapParentOrgUnitId(context.User),
                    ManagerOf = mapper.MapManagerOf(context.User),
                    JobTitle = mapper.MapJobTitle(context.User),
                },
                cancellationToken);

            return Results.Ok(response);
        });

        // One user of the tenant. The route is one of the administration: the role opens
        // the door and the permission of the deny-overrides says which door.
        group.MapGet("/users/{userId}", async (
            string userId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<AppSecurity.GetUserRequest, AppSecurity.GetUserResponse>(
                new AppSecurity.GetUserRequest
                {
                    UserId = userId,
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(new
            {
                response.UserId,
                response.Username,
                response.Email,
                response.DisplayName,
                response.TenantId,
                response.IsActive,
            });
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // The groups of the tenant. The route is one of the administration: the role
        // opens the door and the permission of the deny-overrides says which door.
        group.MapGet("/groups", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            int pageNumber = 1,
            int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<AppSecurity.ListGroupsRequest, AppSecurity.ListGroupsResponse>(
                new AppSecurity.ListGroupsRequest
                {
                    TenantId = actor.TenantOf(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new PagedResult<GroupDto>
            {
                Items = response.Items
                    .Select(group => new GroupDto
                    {
                        GroupId = group.GroupId,
                        Name = group.Name,
                        ParentGroupId = group.ParentGroupId,
                    })
                    .ToArray(),
                PageNumber = response.PageNumber,
                PageSize = response.PageSize,
                TotalCount = response.TotalCount,
            });
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        MapAdministration(group);
    }

    /// <summary>
    /// The administration of the tenant: the users, the groups and the roles.
    /// </summary>
    /// <remarks>
    /// The administration is opened by the role of the caller and by nothing else: the
    /// service principal of the backend-for-frontend carries none of the roles of the
    /// administration, so the backend-for-frontend reaches these routes only in the name
    /// of a caller whose token carries one of them (D13). The permission of the request
    /// says what the caller may do inside the administration: the role opens the door,
    /// and the permission of the deny-overrides says which door.
    /// </remarks>
    private static void MapAdministration(RouteGroupBuilder group)
    {
        // The list of the users and the groups of the tenant. The kind is optional: a
        // caller that asks for the users only is told about the users, and a caller that
        // asks for both is told about both.
        group.MapGet("/", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50,
            [FromQuery(Name = "kind")] string? kind = null) =>
        {
            var response = await dispatcher.SendAsync<
                AppSecurity.ListAdminSubjectsRequest,
                AppSecurity.ListAdminSubjectsResponse>(
                new AppSecurity.ListAdminSubjectsRequest
                {
                    TenantId = actor.TenantOf(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    Kind = AdminInputs.ParseKind(kind),
                },
                cancellationToken);

            return Results.Ok(new AdminSubjectPageDto(
                response.Items.Select(ToSubjectDto).ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                EndpointHelpers.HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // The creation of a user or of a group.
        group.MapPost("/", async (
            AdminSubjectCreateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<
                AppSecurity.CreateAdminSubjectRequest,
                AppSecurity.CreateAdminSubjectResponse>(
                new AppSecurity.CreateAdminSubjectRequest
                {
                    TenantId = actor.TenantOf(),
                    Kind = AdminInputs.ParseRequiredKind(request.Kind),
                    DisplayName = request.DisplayName,
                    Email = request.Email ?? string.Empty,
                    Description = request.Description,
                    Roles = request.Roles ?? [],
                    Members = request.Members ?? [],
                },
                cancellationToken);

            return Results.Created(
                $"/api/v1/users-groups/{response.Subject.Id}",
                ToSubjectDto(response.Subject));
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // One user or one group of the tenant.
        group.MapGet("/{subjectId}", async (
            HttpContext context,
            string subjectId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "kind")] string? kind = null) =>
        {
            var response = await dispatcher.SendAsync<
                AppSecurity.GetAdminSubjectRequest,
                AppSecurity.GetAdminSubjectResponse>(
                new AppSecurity.GetAdminSubjectRequest
                {
                    TenantId = actor.TenantOf(),
                    SubjectId = subjectId,
                    Kind = AdminInputs.ParseKind(kind),
                },
                cancellationToken);

            var subject = ToSubjectDto(response.Subject);

            context.Response.Headers.ETag = $"\"{subject.Etag}\"";

            return Results.Ok(subject);
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // The change of the roles, of the members, of the name or of the state of a user
        // or a group. The change carries the version of the record it changes: a change
        // that carries a version that is not the one of the row changes no row.
        group.MapPatch("/{subjectId}", async (
            HttpContext context,
            string subjectId,
            AdminSubjectUpdateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "kind")] string? kind = null) =>
        {
            var expectedVersion = AdminPreconditions.ExpectedVersion(context.Request);

            var response = await dispatcher.SendAsync<
                AppSecurity.UpdateAdminSubjectRequest,
                AppSecurity.UpdateAdminSubjectResponse>(
                new AppSecurity.UpdateAdminSubjectRequest
                {
                    TenantId = actor.TenantOf(),
                    SubjectId = subjectId,
                    Kind = AdminInputs.ParseKind(kind),
                    DisplayName = request.DisplayName,
                    Description = request.Description,
                    Roles = request.Roles,
                    Members = request.Members,
                    Enabled = request.Enabled,
                    ExpectedVersion = expectedVersion,
                },
                cancellationToken);

            var subject = ToSubjectDto(response.Subject);

            context.Response.Headers.ETag = $"\"{subject.Etag}\"";

            return Results.Ok(subject);
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // The disabling of a user and the removal of a group.
        //
        // The removal is not guarded by the version of the record: the contract of the
        // CMS declares the If-Match on the three routes that change a record, and the
        // removal is not one of them.
        //
        // The answer is a 204: the contract of the CMS declares the route of the
        // removal without a body, and the platform does not edit it. The outcome of the
        // removal — a user disabled or a group removed — is in the record of the trail.
        group.MapDelete("/{subjectId}", async (
            string subjectId,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "kind")] string? kind = null) =>
        {
            await dispatcher.SendAsync<
                AppSecurity.DeleteAdminSubjectRequest,
                AppSecurity.DeleteAdminSubjectResponse>(
                new AppSecurity.DeleteAdminSubjectRequest
                {
                    TenantId = actor.TenantOf(),
                    SubjectId = subjectId,
                    Kind = AdminInputs.ParseKind(kind),
                },
                cancellationToken);

            return Results.NoContent();
        })
            .RequireAuthorization(AdminPortalPolicy.Name);

        // The roles the platform knows. The route is a literal one, so it wins over the
        // parameter of the routes above.
        group.MapGet("/roles", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<
                AppSecurity.ListAdminRolesRequest,
                AppSecurity.ListAdminRolesResponse>(
                new AppSecurity.ListAdminRolesRequest
                {
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            return Results.Ok(new AdminRoleListDto(
                response.Items
                    .Select(role => new AdminRoleDto(
                        role.Name,
                        role.Aliases,
                        role.Permissions))
                    .ToArray()));
        })
            .RequireAuthorization(AdminPortalPolicy.Name);
    }

    private static AdminSubjectDto ToSubjectDto(AppSecurity.AdminSubjectView subject) => subject switch
    {
        AppSecurity.AdminUserView user => new AdminSubjectDto(
            user.Id,
            "user",
            user.DisplayName,
            user.Roles,
            Members: null,
            user.Enabled,
            Description: null,
            user.ManagedOrgUnits,
            user.Version.ToString(System.Globalization.CultureInfo.InvariantCulture)),

        AppSecurity.AdminGroupView group => new AdminSubjectDto(
            group.Id,
            "group",
            group.DisplayName,
            Roles: null,
            group.Members,
            Enabled: null,
            group.Description,
            ManagedOrgUnitIds: null,
            group.Version.ToString(System.Globalization.CultureInfo.InvariantCulture)),

        _ => throw new InvalidOperationException($"The kind '{subject.Kind}' is not one of the administration."),
    };
}
