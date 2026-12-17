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
    public async Task InvokeAsync(HttpContext context, IActorContext actorContext, CorrelationContext correlation)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            actorContext.UserId = ActorClaims.UserOf(context.User);
            actorContext.TenantId = ActorClaims.TenantOf(context.User);
        }

        correlation.CorrelationId = context.Request.Headers[CorrelationContext.HeaderName].FirstOrDefault()
            ?? context.TraceIdentifier;

        actorContext.CorrelationId = correlation.CorrelationId;

        await next(context);
    }
}
