using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Endpoints;
using AppDirectory = WorkflowManager.Application.Directory;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The projection of the HR/AD directory: the people of the tenant and the units they
/// belong to.
/// </summary>
/// <remarks>
/// The projection is read-only: there is no operation on it that writes, and the write
/// that refreshes it belongs to the platform itself. The names of the payloads are the
/// ones of the Correspondence Management System (<c>snake_case</c>), because these are
/// the routes of the CMS and the wire shape of the CMS is frozen.
/// </remarks>
public static class DirectoryEndpoints
{
    public static void MapDirectoryEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/directory")
            .WithTags("Directory")
            .RequireAuthorization()
            .RequireRateLimiting("api");

        group.MapGet("/users", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "search")] string? search = null,
            [FromQuery(Name = "org_unit_id")] Guid? orgUnitId = null,
            [FromQuery(Name = "include_inactive")] bool includeInactive = false,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<AppDirectory.ListDirectoryUsersRequest, AppDirectory.ListDirectoryUsersResponse>(
                new AppDirectory.ListDirectoryUsersRequest
                {
                    TenantId = actor.TenantOf(),
                    Search = search,
                    OrgUnitId = orgUnitId,
                    IncludeInactive = includeInactive,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new DirectoryUserPageDto(
                response.Items
                    .Select(user => new DirectoryUserDto(
                        user.Id,
                        user.DisplayName,
                        user.Email,
                        user.JobTitle,
                        user.OrgUnitId,
                        user.OrgUnitName,
                        user.ManagerOf,
                        user.IsActive))
                    .ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });

        group.MapGet("/org-units", async (
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken,
            [FromQuery(Name = "parent_org_unit_id")] Guid? parentOrgUnitId = null,
            [FromQuery(Name = "search")] string? search = null,
            [FromQuery(Name = "page_number")] int pageNumber = 1,
            [FromQuery(Name = "page_size")] int pageSize = 50) =>
        {
            var response = await dispatcher.SendAsync<AppDirectory.ListDirectoryOrgUnitsRequest, AppDirectory.ListDirectoryOrgUnitsResponse>(
                new AppDirectory.ListDirectoryOrgUnitsRequest
                {
                    TenantId = actor.TenantOf(),
                    ParentOrgUnitId = parentOrgUnitId,
                    Search = search,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                },
                cancellationToken);

            return Results.Ok(new DirectoryOrgUnitPageDto(
                response.Items
                    .Select(unit => new DirectoryOrgUnitDto(
                        unit.Id,
                        unit.Name,
                        unit.NameAr,
                        unit.ParentOrgUnitId,
                        unit.IsActive))
                    .ToArray(),
                response.PageNumber,
                response.PageSize,
                response.TotalCount,
                HasMore(response.PageNumber, response.PageSize, response.TotalCount)));
        });
    }

    /// <summary>
    /// Whether another page follows this one.
    /// </summary>
    private static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;
}

/// <summary>One person of the directory, as the contract of the CMS carries it.</summary>
public sealed record DirectoryUserDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("job_title")] string? JobTitle,
    [property: JsonPropertyName("org_unit_id")] Guid? OrgUnitId,
    [property: JsonPropertyName("org_unit_name")] string? OrgUnitName,
    [property: JsonPropertyName("manager_of")] string? ManagerOf,
    [property: JsonPropertyName("is_active")] bool IsActive);

/// <summary>One page of the people of the directory.</summary>
public sealed record DirectoryUserPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<DirectoryUserDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>One unit of the directory, as the contract of the CMS carries it.</summary>
public sealed record DirectoryOrgUnitDto(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("name_ar")] string? NameAr,
    [property: JsonPropertyName("parent_org_unit_id")] Guid? ParentOrgUnitId,
    [property: JsonPropertyName("is_active")] bool IsActive);

/// <summary>One page of the units of the directory.</summary>
public sealed record DirectoryOrgUnitPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<DirectoryOrgUnitDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);
