using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The traces and the metrics of the platform leave the process: without a collector they
/// are collected and dropped, which is the same as not collecting them at all.
/// </summary>
public class ObservabilityTests
{
    [Fact]
    public async Task The_traces_of_the_platform_reach_the_collector()
    {
        using var collector = new Collector();

        var services = new ServiceCollection();

        services.AddLogging();

        services.AddWorkflowManagerObservability(
            "WorkflowManager",
            logConnectionString: null,
            observability: new ObservabilityOptions
            {
                OtlpEndpoint = collector.Endpoint,
                OtlpProtocol = OtlpExportProtocol.HttpProtobuf,
            });

        await using var provider = services.BuildServiceProvider();

        // The provider has to be resolved, or the pipeline is never built.
        var tracerProvider = provider.GetRequiredService<TracerProvider>();

        using var source = new ActivitySource("WorkflowManager");

        using (var activity = source.StartActivity("the.platform.worked"))
        {
            activity?.SetTag("the.tag", "the value");
        }

        // The exporter batches: the traces leave the process a moment later.
        await collector.WaitForAsync(path => path.Contains("traces", StringComparison.Ordinal));

        var traces = collector.BodyOf(path => path.Contains("traces", StringComparison.Ordinal));

        Assert.Contains("the.platform.worked", traces, StringComparison.Ordinal);

        tracerProvider.Dispose();
    }

    [Fact]
    public void Without_a_collector_nothing_is_exported()
    {
        var services = new ServiceCollection();

        services.AddLogging();

        services.AddWorkflowManagerObservability("WorkflowManager");

        using var provider = services.BuildServiceProvider();

        // The provider is built without an exporter: the traces and the metrics are
        // collected and dropped, and the platform still starts.
        Assert.NotNull(provider.GetRequiredService<TracerProvider>());
    }

    /// <summary>
    /// A collector that stands in for the one a deployment watches: it receives the
    /// exports of the platform over HTTP.
    /// </summary>
    private sealed class Collector : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly List<(string Path, string Body)> _received = [];
        private readonly Task _loop;

        public Collector()
        {
            var port = FreePort();

            Endpoint = $"http://localhost:{port}/";

            _listener.Prefixes.Add(Endpoint);
            _listener.Start();

            _loop = Task.Run(ListenAsync);
        }

        public string Endpoint { get; }

        public string BodyOf(Func<string, bool> path)
        {
            lock (_received)
            {
                return string.Join("\n", _received.Where(entry => path(entry.Path)).Select(entry => entry.Body));
            }
        }

        /// <summary>
        /// The paths the collector received.
        /// </summary>
        public string Paths()
        {
            lock (_received)
            {
                return string.Join(" | ", _received.Select(entry => entry.Path));
            }
        }

        /// <summary>
        /// Waits until the collector has received an export that the path matches.
        /// </summary>
        public async Task WaitForAsync(Func<string, bool> path, int timeoutSeconds = 30)
        {
            var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);

            while (DateTime.UtcNow < deadline)
            {
                lock (_received)
                {
                    if (_received.Any(entry => path(entry.Path)))
                    {
                        return;
                    }
                }

                await Task.Delay(200);
            }

            Assert.Fail($"The collector received nothing. The paths were: {Paths()}.");
        }

        public void Dispose()
        {
            _listener.Stop();
            _listener.Close();

            try
            {
                _loop.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
                // The listener was stopped while it waited.
            }
        }

        private async Task ListenAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;

                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception)
                {
                    return;
                }

                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);

                var body = await reader.ReadToEndAsync();

                lock (_received)
                {
                    _received.Add((context.Request.Url?.AbsolutePath ?? string.Empty, body));
                }

                context.Response.StatusCode = 200;
                context.Response.Close();
            }
        }

        private static int FreePort()
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();

            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;

            listener.Stop();

            return port;
        }
    }
}
