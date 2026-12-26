using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// The settings of the tenant, as the administration sees them.
/// </summary>
public sealed record AdminSettingsView(
    int RetentionAuditYears,
    int RetentionExportsDays,
    int RetentionQuarantineDays,
    string DefaultTimeZone,
    string UpdatedBy,
    DateTimeOffset UpdatedAtUtc);

/// <summary>
/// Reads the settings of the tenant.
/// </summary>
/// <remarks>
/// A tenant that never wrote its settings has the defaults, and the defaults are not a
/// row: the settings of a tenant that has never been administered are the defaults of
/// the platform.
/// </remarks>
public sealed record GetAdminSettingsRequest
    : IRequest<GetAdminSettingsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Admin.Settings.Read";

    public string ResourceType => "SystemSettings";

    public string ResourceId => "settings";

    public string RequiredPermission => PermissionKey.WorkflowSettingsManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record GetAdminSettingsResponse(AdminSettingsView Settings);

public sealed class GetAdminSettingsHandler(
    ISystemSettingsRepository settingsRepository,
    IClock clock)
    : IRequestHandler<GetAdminSettingsRequest, GetAdminSettingsResponse>
{
    public async Task<GetAdminSettingsResponse> HandleAsync(
        GetAdminSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var settings = await settingsRepository.GetAsync(request.TenantId, cancellationToken)
            ?? SystemSettings.CreateDefault(request.TenantId, clock.UtcNow);

        return new GetAdminSettingsResponse(new AdminSettingsView(
            settings.RetentionAuditYears,
            settings.RetentionExportsDays,
            settings.RetentionQuarantineDays,
            settings.DefaultTimeZone,
            settings.UpdatedBy,
            settings.UpdatedAtUtc));
    }
}

/// <summary>
/// Writes the settings of the tenant.
/// </summary>
public sealed record UpdateAdminSettingsRequest
    : IRequest<UpdateAdminSettingsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The officer who writes the settings; the caller of the administration.</summary>
    public string UpdatedBy { get; init; } = string.Empty;

    public int? RetentionAuditYears { get; init; }

    public int? RetentionExportsDays { get; init; }

    public int? RetentionQuarantineDays { get; init; }

    public string? DefaultTimeZone { get; init; }

    public string Action => "Workflow.Admin.Settings.Write";

    public string ResourceType => "SystemSettings";

    public string ResourceId => "settings";

    public string RequiredPermission => PermissionKey.WorkflowSettingsManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["auditYearsChanged"] = (RetentionAuditYears is null ? "no" : "yes"),
            ["exportsDaysChanged"] = (RetentionExportsDays is null ? "no" : "yes"),
            ["quarantineDaysChanged"] = (RetentionQuarantineDays is null ? "no" : "yes"),
            ["timeZoneChanged"] = (DefaultTimeZone is null ? "no" : "yes"),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (RetentionAuditYears is { } auditYears && auditYears < 1)
        {
            yield return new ValidationFailure(nameof(RetentionAuditYears), "The retention of the audit is at least a year.");
        }

        if (RetentionExportsDays is { } exportsDays && exportsDays < 1)
        {
            yield return new ValidationFailure(nameof(RetentionExportsDays), "The retention of the exports is at least a day.");
        }

        if (RetentionQuarantineDays is { } quarantineDays && quarantineDays < 1)
        {
            yield return new ValidationFailure(nameof(RetentionQuarantineDays), "The retention of the quarantine is at least a day.");
        }

        if (DefaultTimeZone is { } timeZone && string.IsNullOrWhiteSpace(timeZone))
        {
            yield return new ValidationFailure(nameof(DefaultTimeZone), "A time zone is required.");
        }
    }
}

public sealed record UpdateAdminSettingsResponse(AdminSettingsView Settings);

public sealed class UpdateAdminSettingsHandler(
    ISystemSettingsRepository settingsRepository,
    IClock clock)
    : IRequestHandler<UpdateAdminSettingsRequest, UpdateAdminSettingsResponse>
{
    public async Task<UpdateAdminSettingsResponse> HandleAsync(
        UpdateAdminSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var current = await settingsRepository.GetAsync(request.TenantId, cancellationToken)
            ?? SystemSettings.CreateDefault(request.TenantId, now);

        var settings = SystemSettings.Create(
            request.TenantId,
            request.RetentionAuditYears ?? current.RetentionAuditYears,
            request.RetentionExportsDays ?? current.RetentionExportsDays,
            request.RetentionQuarantineDays ?? current.RetentionQuarantineDays,
            request.DefaultTimeZone ?? current.DefaultTimeZone,
            string.IsNullOrWhiteSpace(request.UpdatedBy) ? current.UpdatedBy : request.UpdatedBy,
            now);

        await settingsRepository.SaveAsync(settings, cancellationToken);

        return new UpdateAdminSettingsResponse(new AdminSettingsView(
            settings.RetentionAuditYears,
            settings.RetentionExportsDays,
            settings.RetentionQuarantineDays,
            settings.DefaultTimeZone,
            settings.UpdatedBy,
            settings.UpdatedAtUtc));
    }
}

/// <summary>
/// One role a caller of the platform can hold.
/// </summary>
public sealed record AdminRoleView(string Name, IReadOnlyList<string> Permissions, bool System);

/// <summary>
/// The roles the platform knows.
/// </summary>
/// <remarks>
/// The roles are the gates of the surfaces of the platform, and the fine-grained rights
/// of a caller live in the permissions of the deny-overrides. A role that is not a system
/// role is one the tenant writes for itself, and the platform does not know its rights
/// until the tenant grants them.
/// </remarks>
public static class SystemRoles
{
    /// <summary>The administrator of a tenant.</summary>
    public const string Administrator = "Workflow.Admin";

    /// <summary>The operator of the platform; a privilege of the deployment, not of a tenant.</summary>
    public const string PlatformOperator = "Workflow.Platform.Operator";

    /// <summary>The roles the platform knows, and the permissions each of them gates.</summary>
    public static IReadOnlyList<AdminRoleView> All { get; } =
    [
        new AdminRoleView(
            Administrator,
            [
                PermissionKey.WorkflowDefinitionRead.Value,
                PermissionKey.WorkflowDefinitionWrite.Value,
                PermissionKey.WorkflowInstanceStart.Value,
                PermissionKey.WorkflowInstanceRead.Value,
                PermissionKey.WorkflowInstanceAdvance.Value,
                PermissionKey.WorkflowInstanceCancel.Value,
                PermissionKey.WorkflowApprovalRequest.Value,
                PermissionKey.WorkflowApprovalDecide.Value,
                PermissionKey.WorkflowAclManage.Value,
                PermissionKey.WorkflowAuditRead.Value,
                PermissionKey.WorkflowDirectoryRead.Value,
                PermissionKey.WorkflowAdminManage.Value,
                PermissionKey.WorkflowSettingsManage.Value,
            ],
            true),
        new AdminRoleView(
            PlatformOperator,
            [
                PermissionKey.WorkflowJobManage.Value,
                PermissionKey.WorkflowAuditRead.Value,
            ],
            true),
    ];
}

/// <summary>
/// Lists the roles the platform knows.
/// </summary>
public sealed record ListAdminRolesRequest
    : IRequest<ListAdminRolesResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Admin.Roles.List";

    public string ResourceType => "Role";

    public string ResourceId => "roles";

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record ListAdminRolesResponse(IReadOnlyList<AdminRoleView> Items);

public sealed class ListAdminRolesHandler : IRequestHandler<ListAdminRolesRequest, ListAdminRolesResponse>
{
    public Task<ListAdminRolesResponse> HandleAsync(
        ListAdminRolesRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new ListAdminRolesResponse(SystemRoles.All));
}
