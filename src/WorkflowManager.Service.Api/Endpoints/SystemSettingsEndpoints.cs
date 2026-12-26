using System.Text.Json.Serialization;
using WorkflowManager.Application.Requests;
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

            return Results.Ok(ToDto(response.Settings));
        });

        group.MapPatch("/", async (
            AdminSettingsUpdateRequest request,
            IRequestDispatcher dispatcher,
            IActorContext actor,
            CancellationToken cancellationToken) =>
        {
            var response = await dispatcher.SendAsync<
                AppSecurity.UpdateAdminSettingsRequest,
                AppSecurity.UpdateAdminSettingsResponse>(
                new AppSecurity.UpdateAdminSettingsRequest
                {
                    TenantId = actor.TenantOf(),
                    UpdatedBy = actor.UserOf(),
                    RetentionAuditYears = request.RetentionAuditYears,
                    RetentionExportsDays = request.RetentionExportsDays,
                    RetentionQuarantineDays = request.RetentionQuarantineDays,
                    DefaultTimeZone = request.DefaultTimeZone,
                },
                cancellationToken);

            return Results.Ok(ToDto(response.Settings));
        });
    }

    private static AdminSettingsDto ToDto(AppSecurity.AdminSettingsView settings) =>
        new(
            settings.RetentionAuditYears,
            settings.RetentionExportsDays,
            settings.RetentionQuarantineDays,
            settings.DefaultTimeZone,
            settings.UpdatedBy,
            settings.UpdatedAtUtc);
}

/// <summary>The fields of the settings the administration changed.</summary>
public sealed record AdminSettingsUpdateRequest(
    [property: JsonPropertyName("retention_audit_years")] int? RetentionAuditYears,
    [property: JsonPropertyName("retention_exports_days")] int? RetentionExportsDays,
    [property: JsonPropertyName("retention_quarantine_days")] int? RetentionQuarantineDays,
    [property: JsonPropertyName("default_time_zone")] string? DefaultTimeZone);

/// <summary>The settings of the tenant, as the contract of the CMS carries them.</summary>
public sealed record AdminSettingsDto(
    [property: JsonPropertyName("retention_audit_years")] int RetentionAuditYears,
    [property: JsonPropertyName("retention_exports_days")] int RetentionExportsDays,
    [property: JsonPropertyName("retention_quarantine_days")] int RetentionQuarantineDays,
    [property: JsonPropertyName("default_time_zone")] string DefaultTimeZone,
    [property: JsonPropertyName("updated_by")] string UpdatedBy,
    [property: JsonPropertyName("updated_at_utc")] DateTimeOffset? UpdatedAtUtc);
