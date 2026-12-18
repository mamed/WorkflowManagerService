using System.Net;
using WorkflowManager.Service.Api.Health;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The probe of the container: the health check of the image asks the service whether it
/// is ready to serve, and the answer of the probe is the exit code of the process.
/// </summary>
public class HealthProbeTests
{
    [Fact]
    public void The_probe_is_asked_for_by_its_argument()
    {
        Assert.True(HealthProbe.IsRequested(["--healthcheck"]));
        Assert.True(HealthProbe.IsRequested(["--HEALTHCHECK"]));
        Assert.False(HealthProbe.IsRequested([]));
        Assert.False(HealthProbe.IsRequested(["--other"]));
    }

    [Fact]
    public async Task The_probe_says_the_service_is_ready_when_it_answers()
    {
        var port = FreePort();
        var prefix = $"http://localhost:{port}/";

        using var listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        listener.Start();

        var answering = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();

            context.Response.StatusCode = 200;
            context.Response.Close();
        });

        var code = await HealthProbe.RunAsync([prefix + HealthProbe.ReadyPath], CancellationToken.None);

        Assert.Equal(0, code);

        await answering;
    }

    [Fact]
    public async Task The_probe_says_the_service_is_not_ready_when_it_does_not_answer()
    {
        var port = FreePort();

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.ReadyPath}"],
            CancellationToken.None);

        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_probe_says_the_service_is_not_ready_when_it_answers_with_a_failure()
    {
        var port = FreePort();
        var prefix = $"http://localhost:{port}/";

        using var listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        listener.Start();

        var answering = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();

            context.Response.StatusCode = 503;
            context.Response.Close();
        });

        var code = await HealthProbe.RunAsync([prefix + HealthProbe.ReadyPath], CancellationToken.None);

        Assert.Equal(1, code);

        await answering;
    }

    [Fact]
    public void The_probe_asks_the_service_where_it_listens()
    {
        var configured = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");

        try
        {
            // The container listens on every address of the machine, and the wildcard does
            // not answer: the probe asks the host itself.
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", "http://+:8080");

            Assert.Equal(
                $"http://localhost:8080{HealthProbe.ReadyPath}",
                HealthProbe.AddressOf([]));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", configured);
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
