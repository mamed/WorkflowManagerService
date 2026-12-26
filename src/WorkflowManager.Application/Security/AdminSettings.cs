using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Preconditions;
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
    DateTimeOffset? UpdatedAtUtc,
    int Version);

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

public sealed class GetAdminSettingsHandler(ISystemSettingsRepository settingsRepository)
    : IRequestHandler<GetAdminSettingsRequest, GetAdminSettingsResponse>
{
    public async Task<GetAdminSettingsResponse> HandleAsync(
        GetAdminSettingsRequest request,
        CancellationToken cancellationToken)
    {
        // A tenant that never wrote its settings has the defaults, and the defaults are
        // not a write: the moment of the last write is not known, and the answer says so.
        var settings = await settingsRepository.GetAsync(request.TenantId, cancellationToken);

        if (settings is null)
        {
            return new GetAdminSettingsResponse(new AdminSettingsView(
                SystemSettings.DefaultRetentionAuditYears,
                SystemSettings.DefaultRetentionExportsDays,
                SystemSettings.DefaultRetentionQuarantineDays,
                SystemSettings.DefaultZone,
                UpdatedBy: string.Empty,
                UpdatedAtUtc: null,
                Version: RecordVersion.Initial));
        }

        return new GetAdminSettingsResponse(new AdminSettingsView(
            settings.RetentionAuditYears,
            settings.RetentionExportsDays,
            settings.RetentionQuarantineDays,
            settings.DefaultTimeZone,
            settings.UpdatedBy,
            settings.UpdatedAtUtc,
            settings.Version));
    }
}

/// <summary>
/// Writes the settings of the tenant.
/// </summary>
/// <remarks>
/// The writer of the settings is the caller, and the request cannot say who it was: the
/// handler reads it from the actor of the request, so no other caller of the dispatcher
/// can write somebody else's name into the settings of the tenant.
/// <para>
/// The write carries the version of the settings it changes: a write that carries a
/// version that is not the one of the row changes no row.
/// </para>
/// </remarks>
public sealed record UpdateAdminSettingsRequest
    : IRequest<UpdateAdminSettingsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public int? RetentionAuditYears { get; init; }

    public int? RetentionExportsDays { get; init; }

    public int? RetentionQuarantineDays { get; init; }

    public string? DefaultTimeZone { get; init; }

    /// <summary>
    /// The version of the settings the caller saw. A write that carries no version is
    /// refused: the caller has to say which version it changes.
    /// </summary>
    public int? ExpectedVersion { get; init; }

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

        if (ExpectedVersion is null)
        {
            yield return new ValidationFailure(nameof(ExpectedVersion), "The version of the settings is required.");
        }
    }
}

public sealed record UpdateAdminSettingsResponse(AdminSettingsView Settings);

public sealed class UpdateAdminSettingsHandler(
    ISystemSettingsRepository settingsRepository,
    IActorContext actorContext,
    IClock clock)
    : IRequestHandler<UpdateAdminSettingsRequest, UpdateAdminSettingsResponse>
{
    public async Task<UpdateAdminSettingsResponse> HandleAsync(
        UpdateAdminSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var expectedVersion = request.ExpectedVersion
            ?? throw new ValidationException(
            [
                new ValidationFailure("If-Match", "The version of the settings is required."),
            ]);

        // A tenant that never wrote its settings has the defaults, and the defaults are
        // constants of the domain: the answer does not need a row to read them from.
        var current = await settingsRepository.GetAsync(request.TenantId, cancellationToken);

        // The settings take the version that follows the one the caller read: the
        // aggregate holds the version of the record, and the answer of the write and
        // the row of the store report the same number.
        var settings = SystemSettings.Create(
            request.TenantId,
            request.RetentionAuditYears ?? current?.RetentionAuditYears ?? SystemSettings.DefaultRetentionAuditYears,
            request.RetentionExportsDays ?? current?.RetentionExportsDays ?? SystemSettings.DefaultRetentionExportsDays,
            request.RetentionQuarantineDays ?? current?.RetentionQuarantineDays ?? SystemSettings.DefaultRetentionQuarantineDays,
            request.DefaultTimeZone ?? current?.DefaultTimeZone ?? SystemSettings.DefaultZone,
            actorContext.UserId ?? string.Empty,
            now,
            expectedVersion);

        var written = await settingsRepository.TrySaveAsync(settings, expectedVersion, cancellationToken);

        if (!written)
        {
            throw new PreconditionFailedException("SystemSettings", request.TenantId, expectedVersion);
        }

        return new UpdateAdminSettingsResponse(new AdminSettingsView(
            settings.RetentionAuditYears,
            settings.RetentionExportsDays,
            settings.RetentionQuarantineDays,
            settings.DefaultTimeZone,
            settings.UpdatedBy,
            settings.UpdatedAtUtc,
            settings.Version));
    }
}
