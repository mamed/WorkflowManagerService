using System.Collections;
using Serilog.Core;
using Serilog.Events;

namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// Masks the values that must never reach a log: a password, a token, a connection string.
/// The names are matched without regard to case, so <c>AccessToken</c> is masked as well.
/// </summary>
/// <remarks>
/// The list holds the names of the credentials and the names of the payloads that the
/// specification of the CMS forbids in the telemetry (Annex E — "Telemetry Scrub
/// Allowlist"): prompts, bodies, subjects, notes, recipients, emails, file names, OCR
/// text, PINs, <c>proposal.output</c>, <c>proposal.rationale</c> and free-form
/// metadata. The platform stores the tables of the CMS and serves them, so the data of
/// a correspondence passes through it, and its lines must not carry it.
/// </remarks>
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
        "clientsecret",
        "client_secret",
        "bearer",
        "signingkey",
        // The names of the payloads that the specification forbids in the telemetry.
        "prompt",
        "prompts",
        "body",
        "bodies",
        "request_body",
        "response_body",
        "subject",
        "subjects",
        "note",
        "notes",
        "recipient",
        "recipients",
        "email",
        "emails",
        "file_name",
        "file_names",
        "filename",
        "ocr_text",
        "ocrtext",
        "pin",
        "pins",
        "proposal.output",
        "proposal.rationale",
        "metadata",
    };

    /// <summary>
    /// The value that replaces a sensitive one.
    /// </summary>
    public static string Masked => Mask;

    /// <summary>
    /// Whether the name of a property or of an entry holds something sensitive.
    /// </summary>
    public static bool IsSensitive(string name) => SensitiveNames.Contains(name);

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
}

/// <summary>
/// Masks the sensitive values of the payloads the platform logs, whatever shape they
/// have: a dictionary, a record, or an object with properties.
/// </summary>
/// <remarks>
/// The transformation of the platform was not enough: Serilog builds the value of a
/// dictionary on its own, so the transformation never saw it and the password of the
/// payload reached the log. A policy of Serilog is asked for every value that is
/// destructured, and it is the one that masks them.
/// </remarks>
public sealed class SensitiveDataRedactionPolicy : IDestructuringPolicy
{
    /// <summary>
    /// How deep the policy goes. A payload that holds itself would otherwise never end.
    /// </summary>
    private const int MaxDepth = 8;

    [ThreadStatic]
    private static int _depth;

    public bool TryDestructure(
        object value,
        ILogEventPropertyValueFactory propertyValueFactory,
        out LogEventPropertyValue result)
    {
        result = null!;

        if (value is null || value is string)
        {
            // A string is a value, not a structure: Serilog renders it as it is.
            return false;
        }

        if (_depth >= MaxDepth)
        {
            // The payload is deeper than the policy goes: Serilog's own destructuring
            // takes over, and it knows how to stop.
            return false;
        }

        _depth++;

        try
        {
            switch (value)
            {
                case IDictionary dictionary:
                    result = RedactDictionary(dictionary, propertyValueFactory);
                    return true;

                case IEnumerable enumerable:
                    // A list of values: every value of it is masked on its own.
                    result = RedactSequence(enumerable, propertyValueFactory);
                    return true;

                default:
                    if (value.GetType().IsValueType)
                    {
                        return false;
                    }

                    var properties = RedactObject(value, propertyValueFactory);

                    if (properties is null)
                    {
                        return false;
                    }

                    result = properties;
                    return true;
            }
        }
        finally
        {
            _depth--;
        }
    }

    private static LogEventPropertyValue RedactDictionary(
        IDictionary dictionary,
        ILogEventPropertyValueFactory propertyValueFactory)
    {
        var entries = new List<LogEventProperty>();

        foreach (DictionaryEntry entry in dictionary)
        {
            var name = entry.Key?.ToString() ?? string.Empty;

            var value = LogRedaction.IsSensitive(name)
                ? LogRedaction.Masked
                : entry.Value;

            entries.Add(new LogEventProperty(
                name,
                propertyValueFactory.CreatePropertyValue(value, true)));
        }

        return new StructureValue(entries);
    }

    private static LogEventPropertyValue RedactSequence(
        IEnumerable enumerable,
        ILogEventPropertyValueFactory propertyValueFactory)
    {
        var values = new List<LogEventPropertyValue>();

        foreach (var value in enumerable)
        {
            values.Add(propertyValueFactory.CreatePropertyValue(value, true));
        }

        return new SequenceValue(values);
    }

    private static LogEventPropertyValue? RedactObject(
        object value,
        ILogEventPropertyValueFactory propertyValueFactory)
    {
        var properties = value.GetType()
            .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Where(property => property.CanRead && property.GetIndexParameters().Length == 0)
            .ToArray();

        if (properties.Length == 0)
        {
            // There is nothing to mask: Serilog's own destructuring renders the value.
            return null;
        }

        var entries = new List<LogEventProperty>();

        foreach (var property in properties)
        {
            object? propertyValue;

            try
            {
                propertyValue = property.GetValue(value);
            }
            catch (Exception)
            {
                // A property that throws is not worth a log line: the payload is
                // masked as a whole.
                propertyValue = LogRedaction.Masked;
            }

            var masked = LogRedaction.IsSensitive(property.Name)
                ? LogRedaction.Masked
                : propertyValue;

            entries.Add(new LogEventProperty(
                property.Name,
                propertyValueFactory.CreatePropertyValue(masked, true)));
        }

        return new StructureValue(entries);
    }
}

/// <summary>
/// Masks the sensitive values that are logged: a token that is written in a property of
/// the event is masked, whatever the value of it is, and so is a sensitive entry of a
/// payload.
/// </summary>
/// <remarks>
/// Serilog builds the value of a dictionary on its own and never asks a policy about it,
/// so the masking cannot happen while the payload is destructured. The enricher runs
/// when the event is complete: it sees the values as they will be written, and it masks
/// them there.
/// </remarks>
public sealed class SensitivePropertyEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var property in logEvent.Properties.ToArray())
        {
            var masked = LogRedaction.IsSensitive(property.Key)
                ? new ScalarValue(LogRedaction.Masked)
                : Mask(property.Value);

            logEvent.RemovePropertyIfPresent(property.Key);
            logEvent.AddPropertyIfAbsent(new LogEventProperty(property.Key, masked));
        }
    }

    /// <summary>
    /// The value with every sensitive entry of it masked.
    /// </summary>
    private static LogEventPropertyValue Mask(LogEventPropertyValue value) =>
        value switch
        {
            StructureValue structure => new StructureValue(
                structure.Properties
                    .Select(property => LogRedaction.IsSensitive(property.Name)
                        ? new LogEventProperty(property.Name, new ScalarValue(LogRedaction.Masked))
                        : new LogEventProperty(property.Name, Mask(property.Value)))
                    .ToArray()),

            DictionaryValue dictionary => new DictionaryValue(
                dictionary.Elements
                    .Select(element =>
                    {
                        var key = element.Key.Value?.ToString() ?? string.Empty;
                        var maskedValue = LogRedaction.IsSensitive(key)
                            ? new ScalarValue(LogRedaction.Masked)
                            : Mask(element.Value);

                        return new KeyValuePair<ScalarValue, LogEventPropertyValue>(element.Key, maskedValue);
                    })
                    .ToArray()),

            SequenceValue sequence => new SequenceValue(
                sequence.Elements.Select(Mask).ToArray()),

            _ => value,
        };
}
