using System.Text.Json.Serialization;

namespace WorkflowManager.Client.Contracts.Administration;

/// <summary>
/// The user or the group the administration asked for.
/// </summary>
public sealed record AdminSubjectCreateRequest(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("roles")] IReadOnlyList<string>? Roles,
    [property: JsonPropertyName("members")] IReadOnlyList<string>? Members);

/// <summary>
/// The fields the administration changed.
/// </summary>
public sealed record AdminSubjectUpdateRequest(
    [property: JsonPropertyName("display_name")] string? DisplayName,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("roles")] IReadOnlyList<string>? Roles,
    [property: JsonPropertyName("members")] IReadOnlyList<string>? Members,
    [property: JsonPropertyName("enabled")] bool? Enabled);

/// <summary>The fields of the settings the administration changed.</summary>
public sealed record AdminSettingsUpdateRequest(
    [property: JsonPropertyName("retention_audit_years")] int? RetentionAuditYears,
    [property: JsonPropertyName("retention_exports_days")] int? RetentionExportsDays,
    [property: JsonPropertyName("retention_quarantine_days")] int? RetentionQuarantineDays,
    [property: JsonPropertyName("default_time_zone")] string? DefaultTimeZone);

/// <summary>The rule the administration added.</summary>
public sealed record AdminAclEntryCreateRequest(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("effect")] string Effect,
    [property: JsonPropertyName("subject_type")] string SubjectType,
    [property: JsonPropertyName("subject_id")] string SubjectId);

/// <summary>
/// One user or one group of the tenant, as the administration of the tenant sees it.
/// </summary>
/// <remarks>
/// The shape is the one of the CMS: the names of the fields are the ones of the frozen
/// contract of the web client, and the client of the platform reads them as they are.
/// <para>
/// The record carries the tag of its version: the version travels in the standard
/// <c>ETag</c> header of the answer, and the body carries it as well, so a client that
/// only reads the body can still send it back in <c>If-Match</c>.
/// </para>
/// <para>
/// A group has no enabled state, so the record of a group carries no <c>enabled</c>: a
/// field that does not apply to the record is not in the answer.
/// </para>
/// </remarks>
public sealed record AdminSubjectDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("roles"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Roles,
    [property: JsonPropertyName("members"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Members,
    [property: JsonPropertyName("enabled"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? Enabled,
    [property: JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Description,
    [property: JsonPropertyName("manager_of"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? ManagerOf,
    [property: JsonPropertyName("etag")] string Etag);

/// <summary>One page of the users and the groups of the tenant.</summary>
public sealed record AdminSubjectPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<AdminSubjectDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>
/// One role the platform knows, with the names that resolve to it.
/// </summary>
public sealed record AdminRoleDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("aliases")] IReadOnlyList<string> Aliases,
    [property: JsonPropertyName("permissions")] IReadOnlyList<string> Permissions);

/// <summary>The roles the platform knows.</summary>
public sealed record AdminRoleListDto(
    [property: JsonPropertyName("items")] IReadOnlyList<AdminRoleDto> Items);

/// <summary>The settings of the tenant, as the contract of the CMS carries them.</summary>
public sealed record AdminSettingsDto(
    [property: JsonPropertyName("retention_audit_years")] int RetentionAuditYears,
    [property: JsonPropertyName("retention_exports_days")] int RetentionExportsDays,
    [property: JsonPropertyName("retention_quarantine_days")] int RetentionQuarantineDays,
    [property: JsonPropertyName("default_time_zone")] string DefaultTimeZone,
    [property: JsonPropertyName("updated_by")] string UpdatedBy,
    [property: JsonPropertyName("updated_at_utc")] DateTimeOffset? UpdatedAtUtc,
    [property: JsonPropertyName("etag")] string Etag);

/// <summary>
/// One rule of the permissions of the deny-overrides of the tenant.
/// </summary>
/// <remarks>
/// The rule carries the list it belongs to: a rule of the list of the tenant applies to
/// every resource of the tenant, and a rule of the list of a resource applies to that
/// resource alone.
/// </remarks>
public sealed record AdminAclEntryDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("effect")] string Effect,
    [property: JsonPropertyName("subject_type")] string SubjectType,
    [property: JsonPropertyName("subject_id")] string SubjectId,
    [property: JsonPropertyName("acl_id")] string AclId,
    [property: JsonPropertyName("scope")] string Scope,
    [property: JsonPropertyName("inheritance")] string Inheritance);

/// <summary>One page of the rules of the permissions of the tenant.</summary>
public sealed record AdminAclEntryPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<AdminAclEntryDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);
