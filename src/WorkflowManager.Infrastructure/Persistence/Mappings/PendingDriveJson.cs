using System.Text.Json;
using System.Text.Json.Serialization;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The drive of the engine, as the column of the row carries it.
/// </summary>
/// <remarks>
/// The drive is a value of the domain, and the row carries it as JSON: the domain knows
/// nothing about the store, and the store keeps the shape of the drive in one place.
/// </remarks>
internal static class PendingDriveJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// The drive as the column carries it, or nothing when there is no drive.
    /// </summary>
    public static string? ToColumn(this PendingEngineDrive? drive) =>
        drive is null ? null : JsonSerializer.Serialize(drive, Options);

    /// <summary>
    /// The drive the column carries, or nothing when the column is empty.
    /// </summary>
    /// <remarks>
    /// A column that cannot be parsed is not silently treated as empty: returning
    /// <c>null</c> would hide the pending drive from <c>engine.sync</c> forever.
    /// </remarks>
    public static PendingEngineDrive? FromColumn(this string? column)
    {
        if (string.IsNullOrWhiteSpace(column))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PendingEngineDrive>(column, Options);
        }
        catch (JsonException failure)
        {
            throw new InvalidOperationException(
                "The persisted PendingDrive JSON could not be deserialized.",
                failure);
        }
    }
}
