using System.Text.Json;

namespace WorkflowManager.Infrastructure.Engines.Hangfire;

/// <summary>
/// Serializes a job payload. Hangfire stores the arguments of a job, so they have to be
/// plain data.
/// </summary>
public static class WorkflowJobPayload
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static string Serialize(IReadOnlyDictionary<string, string?> payload) =>
        JsonSerializer.Serialize(payload, SerializerOptions);

    public static IReadOnlyDictionary<string, string?> Deserialize(string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return new Dictionary<string, string?>(StringComparer.Ordinal);
        }

        return JsonSerializer.Deserialize<Dictionary<string, string?>>(payloadJson, SerializerOptions)
            ?? new Dictionary<string, string?>(StringComparer.Ordinal);
    }
}
