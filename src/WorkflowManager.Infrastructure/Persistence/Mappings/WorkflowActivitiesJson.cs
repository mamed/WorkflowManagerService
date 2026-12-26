using System.Text.Json;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The activities of a definition, as the column of the row carries them.
/// </summary>
/// <remarks>
/// The activities are a fact of the domain, and the row carries them as JSON: the
/// domain knows nothing about the store, and the store keeps the shape of the
/// activities in one place.
/// </remarks>
internal static class WorkflowActivitiesJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The activities as the column carries them, or nothing when the definition
    /// carries none.
    /// </summary>
    public static string? ToColumn(IReadOnlyList<WorkflowActivity>? activities) =>
        activities is null || activities.Count == 0
            ? null
            : JsonSerializer.Serialize(activities, Options);

    /// <summary>
    /// The activities the column carries, or nothing when the column is empty.
    /// </summary>
    /// <remarks>
    /// A column that cannot be parsed is not silently treated as empty: a definition
    /// whose activities are lost is a definition that would run something else.
    /// </remarks>
    public static IReadOnlyList<WorkflowActivity> FromColumn(string? column)
    {
        if (string.IsNullOrWhiteSpace(column))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<WorkflowActivity>>(column, Options) ?? [];
        }
        catch (JsonException failure)
        {
            throw new InvalidOperationException(
                "The persisted Activities JSON could not be deserialized.",
                failure);
        }
    }
}
