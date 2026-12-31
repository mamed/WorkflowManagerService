using System.Diagnostics;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The W3C <c>traceparent</c> of the caller continues the trace of the platform (§5 of the
/// specification of the CMS): the platform extracts the trace context of the incoming
/// request and carries it on, so a trace that starts at the backend-for-frontend is one
/// trace across the whole chain and not a new trace at every hop.
/// </summary>
/// <remarks>
/// The propagation is the W3C Trace Context one the OTel SDK carries by default: the
/// instrumentation of the platform extracts the <c>traceparent</c> of the request and the
/// server span of the request is a child of it, with the same trace.
/// </remarks>
public class TraceParentTests : IClassFixture<ApiFactory>
{
    /// <summary>A trace id of 32 hexadecimal characters, the shape of a W3C trace.</summary>
    private const string TheTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    /// <summary>A span id of 16 hexadecimal characters, the shape of a W3C span.</summary>
    private const string TheSpanId = "00f067aa0ba902b7";

    private readonly ApiFactory _factory;

    public TraceParentTests(ApiFactory factory) => _factory = factory;

    [PostgresFact]
    public async Task The_traceparent_of_the_caller_continues_the_trace_of_the_platform()
    {
        var captured = new List<ActivityTraceId>();

        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (captured)
                {
                    captured.Add(activity.TraceId);
                }
            },
        };

        ActivitySource.AddActivityListener(listener);

        try
        {
            using var client = _factory.CreateAuthenticatedClient();

            using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
            request.Headers.TryAddWithoutValidation("traceparent", $"00-{TheTraceId}-{TheSpanId}-01");

            await client.SendAsync(request);

            // The server span stops when the request is served, and the callback of the
            // listener lands a moment later: the test waits for the trace it expects.
            var expected = ActivityTraceId.CreateFromString(TheTraceId.AsSpan());

            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                lock (captured)
                {
                    if (captured.Contains(expected))
                    {
                        return;
                    }
                }

                await Task.Delay(100);
            }

            // The trace of the caller is not among the traces the platform served: the
            // traceparent was not carried on, and the platform started a trace of its own.
            // The list is read under the lock the callback writes it under.
            lock (captured)
            {
                Assert.Contains(expected, captured);
            }
        }
        finally
        {
            listener.Dispose();
        }
    }

    [PostgresFact]
    public async Task A_request_without_a_traceparent_is_served_on_a_trace_of_its_own()
    {
        var captured = new List<ActivityTraceId>();

        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (captured)
                {
                    captured.Add(activity.TraceId);
                }
            },
        };

        ActivitySource.AddActivityListener(listener);

        try
        {
            using var client = _factory.CreateAuthenticatedClient();

            await client.GetAsync("/health");

            // The request is served, and the platform serves it on a trace of its own: a
            // request without a traceparent does not break the platform.
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                // The list is read under the same lock the callback writes it under: the
                // callback runs on the thread of the platform, and a read that is not
                // under the lock sees the list while it is being changed.
                lock (captured)
                {
                    if (captured.Count > 0)
                    {
                        break;
                    }
                }

                await Task.Delay(100);
            }

            lock (captured)
            {
                Assert.NotEmpty(captured);
            }
        }
        finally
        {
            listener.Dispose();
        }
    }
}
