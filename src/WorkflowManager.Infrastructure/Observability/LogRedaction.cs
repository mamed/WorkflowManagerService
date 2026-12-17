namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// Masks the values that must never reach a log: a password, a token, a connection string.
/// The names are matched without regard to case, so <c>AccessToken</c> is masked as well.
/// </summary>
public static class LogRedaction
{
    private const string Mask = "***";

    private static readonly HashSet<string> SensitiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "password",
        "secret",
        "token",
        "accesstoken",
        "refreshtoken",
        "connectionstring",
        "apikey",
        "authorization",
        "cookie",
        "secretkey",
        "privatekey",
    };

    /// <summary>
    /// The value that replaces a sensitive one.
    /// </summary>
    public static string Masked => Mask;

    /// <summary>
    /// Transforms a destructured object: every sensitive property is masked.
    /// </summary>
    public static object Transform(object value) => value switch
    {
        IDictionary<string, object> dictionary => Redact(dictionary),
        IReadOnlyDictionary<string, object> readOnly => Redact(readOnly.ToDictionary(entry => entry.Key, entry => entry.Value)),
        _ => value,
    };

    private static Dictionary<string, object> Redact(IDictionary<string, object> source)
    {
        var redacted = new Dictionary<string, object>(source.Count, StringComparer.Ordinal);

        foreach (var entry in source)
        {
            redacted[entry.Key] = IsSensitive(entry.Key) ? Mask : entry.Value;
        }

        return redacted;
    }

    private static bool IsSensitive(string name) => SensitiveNames.Contains(name);
}
