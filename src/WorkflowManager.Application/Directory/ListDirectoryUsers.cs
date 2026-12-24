using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Directory;

/// <summary>
/// Reads a page of the users of the projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The directory is read-only for a caller: the page is the projection of what the
/// platform knows about the people of the tenant, and the caller cannot change it.
/// </remarks>
public sealed record ListDirectoryUsersRequest
    : IRequest<ListDirectoryUsersResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    /// <summary>A fragment matched against the display name and the e-mail of the user.</summary>
    public string? Search { get; init; }

    /// <summary>The unit whose members the page holds.</summary>
    public Guid? OrgUnitId { get; init; }

    /// <summary>
    /// Whether the users who left the organisation are part of the page. They are not,
    /// unless the caller asks for them: a stale row of the directory must not be offered
    /// as a routing target.
    /// </summary>
    public bool IncludeInactive { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Directory.List";

    public string ResourceType => "DirectoryUser";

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

/// <summary>One person of the directory, as the page carries it.</summary>
public sealed record DirectoryUserView(
    string Id,
    string DisplayName,
    string Email,
    string? JobTitle,
    Guid? OrgUnitId,
    string? OrgUnitName,
    string? ManagerOf,
    bool IsActive);

public sealed record ListDirectoryUsersResponse(
    IReadOnlyList<DirectoryUserView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListDirectoryUsersHandler(IDirectoryReader reader)
    : IRequestHandler<ListDirectoryUsersRequest, ListDirectoryUsersResponse>
{
    public async Task<ListDirectoryUsersResponse> HandleAsync(
        ListDirectoryUsersRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var query = new DirectoryUserQuery(
            request.TenantId,
            request.Search,
            request.OrgUnitId,
            request.IncludeInactive);

        var users = await reader.ListUsersAsync(query, page, cancellationToken);

        var total = await reader.CountUsersAsync(query, cancellationToken);

        var items = users
            .Select(user => new DirectoryUserView(
                user.Id,
                user.DisplayName,
                user.Email,
                user.JobTitle,
                user.OrgUnitId,
                user.OrgUnitName,
                user.ManagerOf,
                user.IsActive))
            .ToArray();

        return new ListDirectoryUsersResponse(
            items,
            page.PageNumber,
            page.PageSize,
            total);
    }
}
