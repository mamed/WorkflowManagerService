using Microsoft.AspNetCore.Mvc;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Administration;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Endpoints;
using WorkflowManager.Service.Api.Hosting;
using AppSecurity = WorkflowManager.Application.Security;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The settings of the tenant: how long the trail, the exports and the quarantine are
/// kept, and the zone the timestamps are shown in.
/// </summary>
/// <remarks>
/// The route is not one of the five groups of the administration that the baseline
/// names (D13): the settings are the sixth, and the amendment that records it is written
/// down for the owner of the plan.
/// </remarks>
public static class SystemSettingsEndpoints
{
    public static void MapSystemSettingsEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/system-settings")
            .WithTags("Administration")
            .RequireAuthorization(AdminPortalPolicy.Name)
            .RequireRateLimiting("api");

        group.MapGet("/", async (
            HttpContext context,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<
                AppSecurity.GetAdminSettingsRequest,
                AppSecurity.GetAdminSettingsResponse>(
                new AppSecurity.GetAdminSettingsRequest
                {
                    TenantId = actor.TenantOf(),
                },
                cancellationToken);

            var settings = ToDto(response.Settings);

            context.Response.Headers.ETag = $"\"{settings.Etag}\"";

            return Results.Ok(settings);
        });

        // The write of the settings. It carries the version of the settings it changes:
        // a write that carries a version that is not the one of the row changes no row.
        group.MapPatch("/", async (
            HttpContext context,
            AdminSettingsUpdateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var expectedVersion = AdminPreconditions.ExpectedVersion(context.Request);

            var response = await dispatcher.SendAsync<
                AppSecurity.UpdateAdminSettingsRequest,
                AppSecurity.UpdateAdminSettingsResponse>(
                new AppSecurity.UpdateAdminSettingsRequest
                {
                    TenantId = actor.TenantOf(),
                    ExpectedVersion = expectedVersion,
                    RetentionAuditYears = request.RetentionAuditYears,
                    RetentionExportsDays = request.RetentionExportsDays,
                    RetentionQuarantineDays = request.RetentionQuarantineDays,
                    DefaultTimeZone = request.DefaultTimeZone,
                },
                cancellationToken);

            var settings = ToDto(response.Settings);

            context.Response.Headers.ETag = $"\"{settings.Etag}\"";

            return Results.Ok(settings);
        });
    }

    private static AdminSettingsDto ToDto(AppSecurity.AdminSettingsView settings) =>
        new(
            settings.RetentionAuditYears,
            settings.RetentionExportsDays,
            settings.RetentionQuarantineDays,
            settings.DefaultTimeZone,
            settings.UpdatedBy,
            settings.UpdatedAtUtc,
            settings.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
