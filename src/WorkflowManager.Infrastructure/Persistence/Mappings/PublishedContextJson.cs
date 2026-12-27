using System.Text.Json;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The context the steps of a workflow published, as the column of the row carries it.
/// </summary>
/// <remarks>
/// The context is a value of the domain, and the row carries it as JSON: the domain knows
/// nothing about the store, and the store keeps the shape of the context in one place.
/// </remarks>
internal static class PublishedContextJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The context as the column carries it.
    /// </summary>
    public static string ToColumnOf(this IReadOnlyDictionary<string, string?> context) =>
        JsonSerializer.Serialize(context, Options);

    /// <summary>
    /// The context the column carries, and nothing when the column is empty.
    /// </summary>
    /// <remarks>
    /// A column that cannot be parsed is not silently treated as empty: the steps that
    /// published would lose what they published, and the workflow would carry on without
    /// them.
    /// </remarks>
    public static IReadOnlyDictionary<string, string?> FromColumnOf(this string? column)
    {
        if (string.IsNullOrWhiteSpace(column))
        {
            return new Dictionary<string, string?>(StringComparer.Ordinal);
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string?>>(column, Options)
                ?? new Dictionary<string, string?>(StringComparer.Ordinal);
        }
        catch (JsonException failure)
        {
            throw new InvalidOperationException(
                "The persisted PublishedContext JSON could not be deserialized.",
                failure);
        }
    }
}
