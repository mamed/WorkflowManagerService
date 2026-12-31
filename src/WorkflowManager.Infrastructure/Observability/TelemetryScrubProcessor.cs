using System.Diagnostics;
using OpenTelemetry;

namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// Drops the attributes of a span that are not on the allow-list of the telemetry of the
/// platform, before the span leaves the process.
/// </summary>
/// <remarks>
/// The specification of the CMS (§5) names the fields the telemetry may carry
/// (<see cref="TelemetryFieldAllowList"/>): every other attribute is dropped before the
/// export. The processor runs on the end of every span, before the exporter reads it, so a
/// payload — a prompt, a body, a subject, a recipient, an email, a file name, the text of
/// an OCR, a PIN — never reaches the collector of a deployment.
/// <para>
/// The processor is registered before the exporter of the traces, so it runs first: the
/// exporter reads the attributes that are left, and the ones that are not on the allow-list
/// are gone. A span that carries only allowed attributes is left alone.
/// </para>
/// </remarks>
public sealed class TelemetryScrubProcessor : BaseProcessor<Activity>
{
    /// <inheritdoc />
    public override void OnEnd(Activity data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // The tags are read as a snapshot: the removal of one tag changes the collection
        // the loop walks, and a walk over a changing collection skips the tag after it.
        foreach (var tag in data.TagObjects.ToArray())
        {
            if (!TelemetryFieldAllowList.IsAllowed(tag.Key))
            {
                // Setting a tag to null removes it: the Activity of the SDK has no removal
                // of its own, and a null value is the way a tag is taken away.
                data.SetTag(tag.Key, (object?)null);
            }
        }

        base.OnEnd(data);
    }
}
