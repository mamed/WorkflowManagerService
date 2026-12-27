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
    /// A number of the query, under the first of the names that carries it.
    /// </summary>
    /// <remarks>
    /// The names of the query are read in order, and the first one that carries a
    /// number wins: the name of the frozen contract comes first, and the name the
    /// platform used before comes second, so a caller that sends the old name is not
    /// answered with the first page of the list.
    /// <para>
    /// A name that carries something that is not a number is a request that cannot be
    /// read, and it is refused: a caller that asks for a page of "abc" gets the page it
    /// asked for and not the page of fifty the platform would answer with.
    /// </para>
    /// </remarks>
    /// <param name="query">The query of the request.</param>
    /// <param name="names">The names of the number, in the order they are read.</param>
    public static int? NumberOf(IQueryCollection query, params string[] names)
    {
        foreach (var name in names)
        {
            var sent = query[name];

            if (sent.Count == 0)
            {
                continue;
            }

            if (!int.TryParse(sent[0], System.Globalization.CultureInfo.InvariantCulture, out var value))
            {
                throw new ValidationException(
                [
                    new ValidationFailure(name, $"The '{name}' of the query is not a number."),
                ]);
            }

            return value;
        }

        return null;
    }

    /// <summary>
    /// Whether another page follows this one.
    /// </summary>
    public static bool HasMore(int pageNumber, int pageSize, int totalCount) =>
        (long)pageNumber * pageSize < totalCount;

    /// <summary>
    /// The name of the header that carries the key of the write (D11).
    /// </summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    /// <summary>
    /// The key of the write, as the caller sent it (D11).
    /// </summary>
    /// <param name="http">The request being served.</param>
    public static string KeyOf(HttpContext http) =>
        http.Request.Headers[IdempotencyKeyHeader].ToString();
}
