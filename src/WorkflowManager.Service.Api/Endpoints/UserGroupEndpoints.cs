using System.Security.Claims;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Security;
using WorkflowManager.Service.Api.Endpoints;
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
        });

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
        });
    }
}
