using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Directory;

/// <summary>
/// Reads a page of the organisational units of the projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The units form a tree, and the tree is the routing target of a disposition: it is
/// read straight from the projection and never rebuilt by the caller.
/// </remarks>
public sealed record ListDirectoryOrgUnitsRequest
    : IRequest<ListDirectoryOrgUnitsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The unit whose direct children the page holds.</summary>
    public Guid? ParentOrgUnitId { get; init; }

    /// <summary>A fragment matched against the name of the unit.</summary>
    public string? Search { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Directory.List";

    public string ResourceType => "DirectoryOrgUnit";

    public string ResourceId => "directory";

    public string RequiredPermission => PermissionKey.WorkflowDirectoryRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (Search is { Length: > 256 })
        {
            yield return new ValidationFailure(nameof(Search), "A fragment of the search is at most 256 characters long.");
        }
    }
}

/// <summary>One unit of the directory, as the page carries it.</summary>
public sealed record DirectoryOrgUnitView(
    Guid Id,
    string Name,
    string? NameAr,
    Guid? ParentOrgUnitId,
    bool IsActive);

public sealed record ListDirectoryOrgUnitsResponse(
    IReadOnlyList<DirectoryOrgUnitView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListDirectoryOrgUnitsHandler(IDirectoryReader reader)
    : IRequestHandler<ListDirectoryOrgUnitsRequest, ListDirectoryOrgUnitsResponse>
{
    public async Task<ListDirectoryOrgUnitsResponse> HandleAsync(
        ListDirectoryOrgUnitsRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var query = new DirectoryOrgUnitQuery(
            request.TenantId,
            request.ParentOrgUnitId,
            request.Search);

        var units = await reader.ListOrgUnitsAsync(query, page, cancellationToken);

        var total = await reader.CountOrgUnitsAsync(query, cancellationToken);

        var items = units
            .Select(unit => new DirectoryOrgUnitView(
                unit.Id,
                unit.Name,
                unit.NameAr,
                unit.ParentOrgUnitId,
                unit.IsActive))
            .ToArray();

        return new ListDirectoryOrgUnitsResponse(
            items,
            page.PageNumber,
            page.PageSize,
            total);
    }
}
