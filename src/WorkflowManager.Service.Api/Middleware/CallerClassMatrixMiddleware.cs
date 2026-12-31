using System.Text.Json;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Service.Api.Hosting;

namespace WorkflowManager.Service.Api.Middleware;

/// <summary>
/// The caller-class matrix of the Correspondence Management System (Appendix A of
/// CMS-P1-TS-001 §3). It is the defence in depth of the deployment: the proxy in front of
/// the platform allows only the routes of the CMS, and this middleware refuses the routes
/// a caller class may not reach even when a request arrives anyway.
/// </summary>
/// <remarks>
/// The matrix is a posture of default-deny. A route that no caller class may reach - the
/// jobs of a tenant, the mobile surface of the platform and the dashboard of the scheduler
/// - is refused for every caller. A route that is relayed to an administrator only - the
/// users, the groups, the permissions, the definitions, the instances and the approvals -
/// is refused for a caller that is not an administrator. The routes of an ordinary user
/// and the routes of the service principal pass through to the authorization of the
/// platform, which checks the permission of the caller.
/// <para>
/// The middleware runs only in the deployment of the CMS. The platform on its own serves
/// its own portal and its own mobile companion, and the routes of those are not the routes
/// of the CMS.
/// </para>
/// <para>
/// The paths are matched without regard to the case and at the boundary of a segment: the
/// routing of the host is case-insensitive, so a refusal that read the case would be
/// walked around with a path in another case.
/// </para>
/// </remarks>
public sealed class CallerClassMatrixMiddleware(RequestDelegate next)
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The routes that no caller class may reach. They are blocked at the proxy of the
    /// deployment for every caller, and the platform refuses them as well.
    /// </summary>
    private static readonly string[] BlockedPrefixes =
    [
        "/api/v1/jobs",
        "/api/v1/mobile",
        "/hangfire",
    ];

    /// <summary>
    /// The routes that are relayed to an administrator only. A caller that is not an
    /// administrator - an ordinary user or the service principal of the backend-for-frontend
    /// - is refused with a 403.
    /// </summary>
    private static readonly string[] AdminPrefixes =
    [
        "/api/v1/users-groups",
        "/api/v1/acl",
        "/api/v1/workflow-definitions",
        "/api/v1/workflow-instances",
        "/api/v1/approvals",
    ];

    public async Task InvokeAsync(HttpContext context, CorrelationContext correlation)
    {
        var path = context.Request.Path;

        if (MatchesAny(path, BlockedPrefixes))
        {
            await DenyAsync(
                context,
                correlation,
                "The route is not exposed to any caller in the deployment of the CMS.");

            return;
        }

        // An anonymous request is left to the authorization of the platform, which answers
        // it with a 401: the matrix refuses a caller that is present and is not an
        // administrator, and it does not answer for a caller that did not present a token.
        if (MatchesAny(path, AdminPrefixes) &&
            context.User.Identity?.IsAuthenticated == true &&
            !AdminPortalPolicy.IsSatisfiedBy(context.User))
        {
            await DenyAsync(
                context,
                correlation,
                "The route is relayed to an administrator only.");

            return;
        }

        await next(context);
    }

    /// <summary>
    /// Whether the path begins with any of the prefixes, at the boundary of a segment and
    /// without regard to the case.
    /// </summary>
    private static bool MatchesAny(PathString path, string[] prefixes)
    {
        var value = path.Value;

        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        return prefixes.Any(prefix => MatchesPrefix(value, prefix));
    }

    private static bool MatchesPrefix(string value, string prefix)
    {
        if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // The match ends at the boundary of a segment: "/api/v1/jobs" is the prefix of
        // "/api/v1/jobs" and of "/api/v1/jobs/12", and it is not the prefix of
        // "/api/v1/jobs-archive".
        return value.Length == prefix.Length || value[prefix.Length] == '/';
    }

    private static async Task DenyAsync(HttpContext context, CorrelationContext correlation, string message)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json";

        await context.Response.WriteAsync(
            JsonSerializer.Serialize(new ApiError
            {
                Code = "PermissionDenied",
                Message = message,
                CorrelationId = correlation.CorrelationId,
            }, SerializerOptions),
            cancellationToken: context.RequestAborted);
    }
}
