using System.Text.Json.Serialization;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>The user or the group the administration asked for.</summary>
public sealed record AdminSubjectCreateRequest(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("roles")] IReadOnlyList<string>? Roles,
    [property: JsonPropertyName("members")] IReadOnlyList<string>? Members);

/// <summary>The fields the administration changed.</summary>
public sealed record AdminSubjectUpdateRequest(
    [property: JsonPropertyName("roles")] IReadOnlyList<string>? Roles,
    [property: JsonPropertyName("members")] IReadOnlyList<string>? Members,
    [property: JsonPropertyName("enabled")] bool? Enabled);

/// <summary>One user or one group of the tenant, as the contract of the CMS carries it.</summary>
public sealed record AdminSubjectDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("roles")] IReadOnlyList<string> Roles,
    [property: JsonPropertyName("members")] IReadOnlyList<string> Members,
    [property: JsonPropertyName("enabled")] bool? Enabled);

/// <summary>One page of the users and the groups of the tenant.</summary>
public sealed record AdminSubjectPageDto(
    [property: JsonPropertyName("items")] IReadOnlyList<AdminSubjectDto> Items,
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("page_size")] int PageSize,
    [property: JsonPropertyName("total_count")] int TotalCount,
    [property: JsonPropertyName("has_more")] bool HasMore);

/// <summary>One role the platform knows.</summary>
public sealed record AdminRoleDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("permissions")] IReadOnlyList<string> Permissions,
    [property: JsonPropertyName("system")] bool System);

/// <summary>The roles the platform knows.</summary>
public sealed record AdminRoleListDto(
    [property: JsonPropertyName("items")] IReadOnlyList<AdminRoleDto> Items);
