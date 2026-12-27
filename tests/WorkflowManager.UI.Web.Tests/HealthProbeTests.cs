using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using WorkflowManager.UI.Web.Health;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// The probe of the container: the health check of the image asks the portal over HTTP
/// whether it is ready to serve, and the answer of the probe is the exit code of the
/// process.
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
    public async Task The_probe_says_the_portal_is_ready_when_it_answers()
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
    public async Task The_probe_says_the_portal_is_not_ready_when_it_does_not_answer()
    {
        var port = FreePort();

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.ReadyPath}"],
            CancellationToken.None);

        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_not_ready_when_it_answers_with_a_failure()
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
    public void The_probe_asks_the_portal_where_it_listens()
    {
        // The address of the portal is written as a wildcard in the container, and the
        // wildcard does not answer: the probe asks the host itself.
        var previous = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");

        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", "http://+:8080");

            Assert.Equal($"http://localhost:8080{HealthProbe.ReadyPath}", HealthProbe.AddressOf([]));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", previous);
        }
    }

    [Fact]
    public async Task The_portal_answers_the_probe_over_http()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(HealthProbe.ReadyPath);

        // The path of the probe is the one the image asks, and the portal answers it.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static int FreePort()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);

        listener.Start();

        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;

        listener.Stop();

        return port;
    }
}
