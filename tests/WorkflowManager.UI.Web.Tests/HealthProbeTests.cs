using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.Testing;
using WorkflowManager.UI.Web.Health;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// The probe of the container: the health check of the image asks the portal over HTTP
/// whether it answers, and the answer of the probe is the exit code of the process.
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
    public async Task The_entry_point_of_the_portal_answers_with_the_exit_code_of_the_probe()
    {
        // The probe is the whole of the behaviour of the image when the image asks for
        // it: the entry point of the process has to answer with the exit code of the
        // probe. The portal's own pipeline would block, so the answer of the entry point
        // is the proof that it did not run.
        var closed = FreePort();

        var code = await EntryPointAsync(HealthProbe.Argument, $"http://localhost:{closed}{HealthProbe.HealthPath}");

        // The portal is not running, so the probe says that it does not answer.
        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_entry_point_of_the_portal_answers_zero_when_the_portal_answers()
    {
        // The other side of the entry point: a wiring that always failed would pass the
        // test above, so the entry point is driven against a portal that answers as well.
        var port = FreePort();
        var prefix = $"http://localhost:{port}/";

        using var listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        listener.Start();

        var answering = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();

            context.Response.StatusCode = 200;
            await WriteHealthyAsync(context.Response);
            context.Response.Close();
        });

        var code = await EntryPointAsync(HealthProbe.Argument, prefix + HealthProbe.HealthPath);

        Assert.Equal(0, code);

        await answering;
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_alive_when_it_answers()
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
            await WriteHealthyAsync(context.Response);
            context.Response.Close();
        });

        var code = await HealthProbe.RunAsync([prefix + HealthProbe.HealthPath], CancellationToken.None);

        Assert.Equal(0, code);

        await answering;
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_not_alive_when_it_does_not_answer()
    {
        var port = FreePort();

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.HealthPath}"],
            CancellationToken.None);

        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_not_alive_when_it_answers_with_a_failure()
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

        var code = await HealthProbe.RunAsync([prefix + HealthProbe.HealthPath], CancellationToken.None);

        Assert.Equal(1, code);

        await answering;
    }

    [Fact]
    public async Task The_probe_does_not_accept_a_foreign_listener_on_the_port()
    {
        // Something that is not the portal answers 200 on the port of the container: the
        // probe reads the answer of the portal and not only its status code.
        var port = FreePort();
        var prefix = $"http://localhost:{port}/";

        using var listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        listener.Start();

        var answering = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();

            context.Response.StatusCode = 200;
            await WriteHealthyAsync(context.Response, "something else");
            context.Response.Close();
        });

        var code = await HealthProbe.RunAsync([prefix + HealthProbe.HealthPath], CancellationToken.None);

        Assert.Equal(1, code);

        await answering;
    }

    [Fact]
    public void The_probe_asks_the_portal_where_it_listens()
    {
        // The address of the portal is written as a wildcard in the container, and the
        // wildcard does not answer: the probe asks the host itself.
        Assert.Equal(
            $"http://localhost:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf([], "http://+:8080"));
    }

    [Fact]
    public void The_probe_asks_the_path_of_the_probe_when_the_address_names_none()
    {
        // A named address that carries no path is asked for the path of the probe: the
        // caller that names the portal does not have to name its path as well.
        Assert.Equal(
            $"http://localhost:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf(["http://localhost:8080"], "http://+:8080"));

        // A named address that carries a path is asked for that path.
        Assert.Equal(
            "http://localhost:8080/health",
            HealthProbe.AddressOf(["http://localhost:8080/health"], "http://+:8080"));
    }

    [Fact]
    public void The_probe_falls_back_to_the_address_of_the_deployment()
    {
        Assert.Equal(
            $"http://localhost:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf([], string.Empty));
    }

    [Fact]
    public void The_probe_rewrites_the_host_of_the_wildcard_and_not_the_path()
    {
        // A '+' is a legal character of a path and of a query: only the host of the
        // address is rewritten, so a path that carries one keeps it.
        Assert.Equal(
            "http://localhost:8080/a+b",
            HealthProbe.AddressOf(["http://localhost:8080/a+b"], string.Empty));

        Assert.Equal(
            "http://localhost:8080/health?x=a+b",
            HealthProbe.AddressOf(["http://+:8080/?x=a+b"], string.Empty));
    }

    [Fact]
    public async Task The_portal_answers_the_probe_over_http()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(HealthProbe.HealthPath);

        // The path of the probe is the one the image asks, and the portal answers it.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // The answer of the portal is the one the probe reads.
        Assert.Equal(HealthProbe.HealthyAnswer, (await response.Content.ReadAsStringAsync()).Trim());
    }

    /// <summary>
    /// The exit code of the entry point of the portal, when it is asked for the probe.
    /// </summary>
    private static async Task<int> EntryPointAsync(params string[] args)
    {
        var entryPoint = typeof(Program).Assembly.EntryPoint
            ?? throw new InvalidOperationException("The portal has no entry point.");

        var invocation = entryPoint.Invoke(null, [args]);

        return invocation is Task<int> running
            ? await running.WaitAsync(TimeSpan.FromSeconds(30))
            : (int)invocation!;
    }

    private static async Task WriteHealthyAsync(HttpListenerResponse response, string answer = "Healthy")
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(answer);

        response.ContentType = "text/plain";
        response.ContentLength64 = bytes.Length;

        await response.OutputStream.WriteAsync(bytes);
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
