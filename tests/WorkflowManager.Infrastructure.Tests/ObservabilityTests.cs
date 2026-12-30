using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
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

    [Fact]
    public async Task The_traces_of_the_platform_carry_the_name_of_the_service()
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

        var tracerProvider = provider.GetRequiredService<TracerProvider>();

        using var source = new ActivitySource("WorkflowManager");

        using (var activity = source.StartActivity("the.platform.worked"))
        {
            activity?.SetTag("the.tag", "the value");
        }

        await collector.WaitForAsync(path => path.Contains("traces", StringComparison.Ordinal));

        var traces = collector.BodyOf(path => path.Contains("traces", StringComparison.Ordinal));

        // A collector that watches several services tells them apart by the name of the
        // service, so the name is a resource attribute of every span.
        Assert.Contains("service.name", traces, StringComparison.Ordinal);
        Assert.Contains("WorkflowManager", traces, StringComparison.Ordinal);

        tracerProvider.Dispose();
    }

    [Fact]
    public async Task An_endpoint_that_already_carries_the_path_of_the_traces_is_not_doubled()
    {
        using var collector = new Collector(ObservabilitySetup.TracesPath);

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

        var tracerProvider = provider.GetRequiredService<TracerProvider>();

        using var source = new ActivitySource("WorkflowManager");

        using (var activity = source.StartActivity("the.platform.worked"))
        {
            activity?.SetTag("the.tag", "the value");
        }

        await collector.WaitForAsync(path => path.Contains("traces", StringComparison.Ordinal));

        // The path of the signal is part of the endpoint: a collector that is named with
        // the path of the signal is not given it twice.
        Assert.Equal(
            ObservabilitySetup.TracesPath,
            collector.PathsOf(path => path.Contains("traces", StringComparison.Ordinal)));

        tracerProvider.Dispose();
    }

    [Fact]
    public async Task An_endpoint_that_already_carries_the_path_of_the_metrics_is_not_doubled()
    {
        // The metrics leave the process every minute by default, and the test does not
        // wait a minute for a path.
        var interval = Environment.GetEnvironmentVariable("OTEL_METRIC_EXPORT_INTERVAL");

        try
        {
            Environment.SetEnvironmentVariable("OTEL_METRIC_EXPORT_INTERVAL", "1000");

            await AssertTheMetricsPathIsNotDoubledAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable("OTEL_METRIC_EXPORT_INTERVAL", interval);
        }
    }

    private static async Task AssertTheMetricsPathIsNotDoubledAsync()
    {
        using var collector = new Collector(ObservabilitySetup.MetricsPath);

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

        var meterProvider = provider.GetRequiredService<MeterProvider>();

        // The metrics of the runtime are exported on their own, so the collector hears
        // them without a request of the platform.
        await collector.WaitForAsync(path => path.Contains("metrics", StringComparison.Ordinal));

        // The path of the signal is part of the endpoint: a collector that is named with
        // the path of the signal is not given it twice.
        Assert.Equal(
            ObservabilitySetup.MetricsPath,
            collector.PathsOf(path => path.Contains("metrics", StringComparison.Ordinal)));

        meterProvider.Dispose();
    }

    [Fact]
    public void The_endpoint_of_a_signal_carries_the_path_of_the_signal()
    {
        Assert.Equal(
            "http://localhost:4318/v1/traces",
            ObservabilitySetup.WithSignalPath(new Uri("http://localhost:4318"), ObservabilitySetup.TracesPath)
                .AbsoluteUri);

        Assert.Equal(
            "http://localhost:4318/v1/metrics",
            ObservabilitySetup.WithSignalPath(new Uri("http://localhost:4318/"), ObservabilitySetup.MetricsPath)
                .AbsoluteUri);

        // An endpoint that already carries the path is left alone.
        Assert.Equal(
            "http://localhost:4318/v1/traces",
            ObservabilitySetup
                .WithSignalPath(new Uri("http://localhost:4318/v1/traces"), ObservabilitySetup.TracesPath)
                .AbsoluteUri);
    }

    /// <summary>
    /// A collector that stands in for the one a deployment watches: it receives the
    /// exports of the platform over HTTP.
    /// </summary>
    internal sealed class Collector : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly List<(string Path, string Body)> _received = [];
        private readonly Task _loop;

        public Collector(string path = "/")
        {
            var port = FreePort();

            Endpoint = $"http://localhost:{port}{path}";

            _listener.Prefixes.Add($"http://localhost:{port}/");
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
        /// The one path the collector received that matches.
        /// </summary>
        public string PathsOf(Func<string, bool> path)
        {
            lock (_received)
            {
                return string.Join(
                    " | ",
                    _received.Where(entry => path(entry.Path)).Select(entry => entry.Path));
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
