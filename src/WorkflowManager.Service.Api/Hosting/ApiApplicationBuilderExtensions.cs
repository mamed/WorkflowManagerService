using Hangfire;
using Serilog;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Service.Api.Endpoints;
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

        // The shape of the deployment decides which routes exist: the invocations of the
        // AI Manager and the dashboard of the scheduler are not routes of a deployment
        // that has no AI Manager and no dashboard.
        var profile = DeploymentProfileReader.Read(app.Configuration);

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
        app.MapTaskEndpoints();
        app.MapApprovalStepEndpoints();
        app.MapAclEndpoints();
        app.MapAuditEndpoints();
        app.MapCmsAuditEndpoints();
        app.MapJobEndpoints();
        app.MapUserGroupEndpoints();
        app.MapSystemSettingsEndpoints();
        app.MapDirectoryEndpoints();
        app.MapReferenceNumberEndpoints();
        app.MapCorrespondenceEndpoints();
        app.MapBoxEndpoints();
        app.MapAttachmentEndpoints();
        app.MapNoteEndpoints();
        app.MapTransferEndpoints();
        app.MapSignEndpoints();
        app.MapTrackingEndpoints();
        app.MapCorrespondenceLinkEndpoints();
        app.MapDelegationEndpoints();
        app.MapOcrJobEndpoints();
        app.MapAiRunEndpoints();
        app.MapDocumentTemplateEndpoints();
        app.MapGraphSpecEndpoints();
        app.MapSignatureRecordEndpoints();
        app.MapMobileEndpoints();

        // The invocations of the AI Manager are the record of the calls the platform made
        // to the AI Manager. A deployment that has no AI Manager makes no such call, and
        // the route is not there: a route that answers an empty list says the platform
        // never asks the AI Manager, and that is not true of every deployment.
        if (profile == DeploymentProfile.Platform)
        {
            app.MapAiInvocationEndpoints();
        }

        app.MapHub<WorkflowHub>(WorkflowHubContract.Path)
            .RequireRateLimiting("api");

        // The scheduler's dashboard shows the jobs of every tenant, so it is guarded by a
        // privilege of the platform and not by the role of a tenant. It is also a route
        // that is not there in a deployment that does not have it: the dashboard of the
        // platform is no route of the Correspondence Management System.
        if (profile == DeploymentProfile.Platform &&
            app.Configuration.GetValue("Jobs:DashboardEnabled", true))
        {
            app.MapHangfireDashboardWithAuthorizationPolicy(
                PlatformOperatorPolicy.Name,
                "/hangfire",
                new DashboardOptions { DashboardTitle = "Workflow Manager — background jobs" },
                app.Services.GetRequiredService<JobStorage>());
        }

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
