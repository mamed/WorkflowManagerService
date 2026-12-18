using Hangfire;
using Serilog;
using WorkflowManager.Service.Api.Endpoints;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Service.Api.Hubs;
using WorkflowManager.Service.Api.Middleware;

namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// The request pipeline of the host.
/// </summary>
public static class ApiApplicationBuilderExtensions
{
    public static WebApplication UseWorkflowManagerApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // The headers of the proxy are read before anything else: the redirect to HTTPS
        // and the limit of the tenant have to know whether the caller speaks TLS.
        app.UseForwardedHeaders();

        // The exception handling is the middleware's own, so the errors are written in
        // the shape the contracts define.
        app.UseSerilogRequestLogging();
        app.UseMiddleware<ExceptionHandlingMiddleware>();

        // The redirect and the strict transport header are only for a deployment that
        // serves TLS; in development the service listens on HTTP and the redirect would
        // break every call.
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
            app.UseHttpsRedirection();
        }

        app.UseCors();

        app.UseAuthentication();

        // The actor is read from the token, so the middleware runs after the token has
        // been validated.
        app.UseMiddleware<ActorContextMiddleware>();

        app.UseAuthorization();

        // The limiter runs after the token has been validated, so the limit belongs to the
        // tenant of the caller and not to the platform as a whole.
        app.UseRateLimiter();

        app.MapWorkflowDefinitionEndpoints();
        app.MapWorkflowInstanceEndpoints();
        app.MapApprovalEndpoints();
        app.MapAclEndpoints();
        app.MapAuditEndpoints();
        app.MapAiInvocationEndpoints();
        app.MapJobEndpoints();
        app.MapUserGroupEndpoints();
        app.MapMobileEndpoints();

        app.MapHub<WorkflowHub>(WorkflowHubContract.Path)
            .RequireRateLimiting("api");

        // The scheduler's dashboard shows the jobs of every tenant, so it is guarded by a
        // privilege of the platform and not by the role of a tenant.
        app.MapHangfireDashboardWithAuthorizationPolicy(
            PlatformOperatorPolicy.Name,
            "/hangfire",
            new DashboardOptions { DashboardTitle = "Workflow Manager — background jobs" },
            app.Services.GetRequiredService<JobStorage>());

        app.MapHealthChecks("/health", new()
        {
            Predicate = _ => false,
        });

        app.MapHealthChecks("/health/ready", new()
        {
            Predicate = check => check.Tags.Contains("ready"),
        });

        return app;
    }
}
