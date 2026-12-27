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
        using var listener = StartListening(out var port);

        var answering = AnsweringAsync(listener, HealthProbe.ReadyAnswer);

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.ReadyPath}"],
            CancellationToken.None);

        await answering;

        Assert.Equal(0, code);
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
        using var listener = StartListening(out var port);

        var answering = AnsweringAsync(listener, HealthProbe.ReadyAnswer, statusCode: 503);

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.ReadyPath}"],
            CancellationToken.None);

        await answering;

        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_probe_does_not_accept_a_foreign_listener_on_the_port()
    {
        // Something that is not the service answers 200 on the port of the container: the
        // probe reads the answer of the service and not only its status code.
        using var listener = StartListening(out var port);

        var answering = AnsweringAsync(listener, "something else");

        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.ReadyPath}"],
            CancellationToken.None,
            reasons);

        await answering;

        Assert.Equal(1, code);

        // The body of a stranger is not written to the log of the container - only its
        // size is: the body is the data of the caller of the port.
        var said = reasons.ToString();

        Assert.Contains("a body of 14 characters", said, StringComparison.Ordinal);
        Assert.DoesNotContain("something else", said, StringComparison.Ordinal);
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

    [Fact]
    public void The_probe_rewrites_the_host_of_the_wildcard_and_not_the_path()
    {
        // A '+' is a legal character of a path and of a query: only the host of the
        // address is rewritten, so a path that carries one keeps it.
        Assert.Equal(
            $"http://localhost:8080/a+b",
            HealthProbe.AddressOf(["http://+:8080/a+b"], string.Empty));

        Assert.Equal(
            $"http://localhost:8080{HealthProbe.ReadyPath}?x=a+b",
            HealthProbe.AddressOf(["http://+:8080?x=a+b"], string.Empty));
    }

    [Fact]
    public void The_probe_asks_the_path_of_the_readiness_when_the_address_names_none()
    {
        // A named address that carries no path is asked for the path of the readiness: the
        // caller that names the service does not have to name its path as well.
        Assert.Equal(
            $"http://localhost:8080{HealthProbe.ReadyPath}",
            HealthProbe.AddressOf(["http://localhost:8080"], string.Empty));
    }

    [Fact]
    public async Task The_probe_says_the_service_is_not_ready_when_the_address_is_not_one_it_can_ask()
    {
        // A file is not a thing the probe can ask: the answer of the probe is the exit
        // code of the process, and a failure is a failure.
        var code = await HealthProbe.RunAsync(["file:///etc/passwd"], CancellationToken.None);

        Assert.Equal(1, code);
    }

    /// <summary>
    /// A listener that answers one request, so that the probe has something to ask.
    /// </summary>
    /// <remarks>
    /// The port is taken from a port that was free a moment ago, and another test of the
    /// assembly may take it in between: a listener that cannot be started is started
    /// again on another port.
    /// </remarks>
    private static HttpListener StartListening(out int port)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var candidate = FreePort();
            var listener = new HttpListener();

            listener.Prefixes.Add($"http://localhost:{candidate}/");

            try
            {
                listener.Start();

                port = candidate;

                return listener;
            }
            catch (HttpListenerException)
            {
                listener.Close();
            }
        }

        throw new InvalidOperationException("The test could not take a port for its listener.");
    }

    private static async Task AnsweringAsync(HttpListener listener, string answer, int statusCode = 200)
    {
        var context = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(30));

        context.Response.StatusCode = statusCode;

        var bytes = System.Text.Encoding.UTF8.GetBytes(answer);

        context.Response.ContentType = "text/plain";
        context.Response.ContentLength64 = bytes.Length;

        await context.Response.OutputStream.WriteAsync(bytes);

        context.Response.Close();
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
