namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// The fields the telemetry of the platform may carry: the allow-list of the
/// specification of the CMS (§5 — "Observability, traceparent &amp; Telemetry Scrub").
/// </summary>
/// <remarks>
/// The OTel collector of a deployment exports <strong>only</strong> these fields and drops
/// every other attribute before it exports. The list is the single source of truth of that
/// rule: the collector of a deployment is configured with it, and the scrub processor of
/// the platform drops the attributes that are not on it before they leave the process.
/// <para>
/// The list holds the correlation of a request (<c>correlation_id</c>), the identity of a
/// trace (<c>trace_id</c>, <c>span_id</c>), the shape of the request that was served
/// (<c>http.method</c>, <c>http.route</c>, <c>http.status_code</c>), the service that
/// served it (<c>service.name</c>), the tenant and the reservation it was made for
/// (<c>tenant_id</c>, <c>reservation_id</c>), and the outcome of it (<c>error.code</c>,
/// <c>duration_ms</c>). A payload — a prompt, a body, a subject, a recipient, an email, a
/// file name, the text of an OCR, a PIN — is never on the list, so it never reaches the
/// telemetry of the platform.
/// </para>
/// </remarks>
public static class TelemetryFieldAllowList
{
    /// <summary>
    /// The eleven fields the telemetry of the platform may carry, in the order the
    /// specification of the CMS names them.
    /// </summary>
    public static readonly IReadOnlyList<string> Fields =
    [
        "correlation_id",
        "trace_id",
        "span_id",
        "http.method",
        "http.route",
        "http.status_code",
        "service.name",
        "tenant_id",
        "reservation_id",
        "error.code",
        "duration_ms",
    ];

    private static readonly HashSet<string> FieldSet = new(Fields, StringComparer.Ordinal);

    /// <summary>
    /// Whether a field is on the allow-list: a field that is not on it is dropped before
    /// the telemetry leaves the process.
    /// </summary>
    public static bool IsAllowed(string field)
    {
        ArgumentNullException.ThrowIfNull(field);

        return FieldSet.Contains(field);
    }
}
