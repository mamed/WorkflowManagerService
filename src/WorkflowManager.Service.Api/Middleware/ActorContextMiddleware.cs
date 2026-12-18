using WorkflowManager.Application.Requests;
using WorkflowManager.Service.Api.Hosting;

namespace WorkflowManager.Service.Api.Middleware;

/// <summary>
/// Fills the actor context of the request from the validated token, so the Application
/// layer never reads the token itself. The tenant comes from the token and never from the
/// request body: a client cannot ask for another tenant's data.
/// </summary>
public sealed class ActorContextMiddleware(RequestDelegate next)
{
    /// <summary>The longest correlation id the platform accepts.</summary>
    public const int MaxCorrelationIdLength = 128;

    public async Task InvokeAsync(HttpContext context, IActorContext actorContext, CorrelationContext correlation)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            actorContext.UserId = ActorClaims.UserOf(context.User);
            actorContext.TenantId = ActorClaims.TenantOf(context.User);
        }

        correlation.CorrelationId = CorrelationIdOf(context);

        actorContext.CorrelationId = correlation.CorrelationId;

        await next(context);
    }

    /// <summary>
    /// The correlation id of the request: the one the caller sent, when it is one the
    /// platform can carry, and the id of the trace otherwise.
    /// </summary>
    /// <remarks>
    /// The correlation id ends up in a log line and in a column of a row, so a caller
    /// cannot put a newline or a very long text in it. A header that is not usable is
    /// refused: the request keeps the id of its trace.
    /// </remarks>
    private static string CorrelationIdOf(HttpContext context)
    {
        var sent = context.Request.Headers[CorrelationContext.HeaderName].FirstOrDefault();

        return IsUsable(sent) ? sent! : context.TraceIdentifier;
    }

    /// <summary>
    /// Whether the correlation id the caller sent can be carried: it is not empty, it is
    /// not longer than the column of the row, and it holds no control character.
    /// </summary>
    private static bool IsUsable(string? correlationId)
    {
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            return false;
        }

        if (correlationId.Length > MaxCorrelationIdLength)
        {
            return false;
        }

        foreach (var character in correlationId)
        {
            if (char.IsControl(character))
            {
                return false;
            }
        }

        return true;
    }
}
