using WorkflowManager.Application.Requests;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The small helpers the endpoints share.
/// </summary>
public static class EndpointHelpers
{
    /// <summary>
    /// The tenant of the caller. It comes from the token, never from the request body, so
    /// a client cannot reach another tenant's data.
    /// </summary>
    public static string TenantOf(this IActorContext actor) =>
        actor.TenantId ?? throw new UnauthorizedAccessException("The token carries no tenant.");

    /// <summary>
    /// The user of the caller, for the operations that act on behalf of somebody.
    /// </summary>
    public static string UserOf(this IActorContext actor) =>
        actor.UserId ?? throw new UnauthorizedAccessException("The token carries no user.");

    /// <summary>
    /// Whether another page follows this one.
    /// </summary>
    public static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;
}
