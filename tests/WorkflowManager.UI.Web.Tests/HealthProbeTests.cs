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
        using var listener = StartListening(out var port);

        var answering = AnsweringAsync(listener, "Healthy");

        var code = await EntryPointAsync(HealthProbe.Argument, $"http://localhost:{port}{HealthProbe.HealthPath}");

        await answering;

        Assert.Equal(0, code);
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_alive_when_it_answers()
    {
        using var listener = StartListening(out var port);

        var answering = AnsweringAsync(listener, "Healthy");

        var code = await HealthProbe.RunAsync([$"http://localhost:{port}{HealthProbe.HealthPath}"], CancellationToken.None);

        await answering;

        Assert.Equal(0, code);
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
        using var listener = StartListening(out var port);

        var answering = AnsweringAsync(listener, "Healthy", statusCode: 503);

        var code = await HealthProbe.RunAsync([$"http://localhost:{port}{HealthProbe.HealthPath}"], CancellationToken.None);

        await answering;

        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_probe_does_not_accept_a_foreign_listener_on_the_port()
    {
        // Something that is not the portal answers 200 on the port of the container: the
        // probe reads the answer of the portal and not only its status code.
        using var listener = StartListening(out var port);

        var answering = AnsweringAsync(listener, "something else");

        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.HealthPath}"],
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
    public async Task The_probe_does_not_follow_a_redirect()
    {
        // Something that is not the portal answers with a redirect to a place that does
        // answer: the probe asks the portal it was told to ask, and it does not follow a
        // redirect to somewhere else. A probe that followed it would find the answer of
        // the portal there and would say that the portal is alive.
        using var listener = StartListening(out var port);
        using var elsewhere = StartListening(out var otherPort);

        var redirecting = AnsweringAsync(
            listener,
            "moved",
            statusCode: 307,
            location: $"http://localhost:{otherPort}{HealthProbe.HealthPath}");

        // The place the redirect names answers as well - and it is never asked.
        var answering = AnsweringAsync(elsewhere, HealthProbe.HealthyAnswer);

        _ = answering.ContinueWith(task => _ = task.Exception, TaskScheduler.Default);

        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.HealthPath}"],
            CancellationToken.None,
            reasons);

        await redirecting;

        Assert.Equal(1, code);

        var said = reasons.ToString();

        // The answer of the place the redirect names was never read: the reason carries
        // the redirect itself.
        Assert.Contains("with a redirect to", said, StringComparison.Ordinal);
        Assert.Contains("307", said, StringComparison.Ordinal);
        Assert.False(answering.IsCompleted);
    }

    [Fact]
    public async Task The_probe_does_not_buffer_the_body_of_a_stranger()
    {
        // A foreign listener answers with a body that is far bigger than the answer of a
        // health check: the probe reads a little of it and not all of it.
        using var listener = StartListening(out var port);

        var answering = AnsweringAsync(listener, new string('x', 4 * HealthProbe.MaxBodyBytes));

        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{port}{HealthProbe.HealthPath}"],
            CancellationToken.None,
            reasons);

        await answering;

        Assert.Equal(1, code);

        var said = reasons.ToString();

        // The probe never got as far as reading the body: the answer of a stranger is
        // refused before it is compared, and it is never written to the log of the
        // container.
        Assert.Contains("more than the probe reads", said, StringComparison.Ordinal);
        Assert.DoesNotContain("xxxx", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_probe_refuses_an_address_that_names_no_host()
    {
        // An address of the web that names no host cannot be read, and the reason says
        // so: it is not another scheme, and it is not a name the probe can ask.
        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            ["http://"],
            CancellationToken.None,
            reasons,
            "http://localhost:8080");

        Assert.Equal(1, code);

        var said = reasons.ToString();

        Assert.Contains("names no host", said, StringComparison.Ordinal);
        Assert.Contains("http://", said, StringComparison.Ordinal);
    }

    [Fact]
    public void The_probe_asks_the_ports_of_the_deployment_when_the_addresses_are_empty()
    {
        // An empty variable is no variable: the host treats it as unset, and so does the
        // probe - otherwise it would ask the default address of a portal that listens
        // somewhere else.
        var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");

        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", string.Empty);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", "8099");

            Assert.Equal(
                $"http://localhost:8099{HealthProbe.HealthPath}",
                HealthProbe.AddressOf([]));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", urls);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", ports);
        }
    }

    [Fact]
    public void The_probe_asks_the_https_port_of_the_deployment()
    {
        // A deployment that serves https only names its https ports, and the probe asks
        // the host itself on the first of them.
        var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
        var https = Environment.GetEnvironmentVariable("ASPNETCORE_HTTPS_PORTS");

        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", null);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", null);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTPS_PORTS", "8443");

            Assert.Equal(
                $"https://localhost:8443{HealthProbe.HealthPath}",
                HealthProbe.AddressOf([]));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", urls);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", ports);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTPS_PORTS", https);
        }
    }

    [Fact]
    public async Task The_probe_refuses_ports_it_cannot_ask()
    {
        // A value of the ports that names no port is a mistake of the deployment, and the
        // probe says so instead of asking the default address of a portal that listens
        // somewhere else.
        var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");

        using var reasons = new StringWriter();

        int code;

        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", null);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", "not a port");

            code = await HealthProbe.RunAsync([], CancellationToken.None, reasons);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", urls);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", ports);
        }

        Assert.Equal(1, code);

        var said = reasons.ToString();

        Assert.Contains("ASPNETCORE_HTTP_PORTS", said, StringComparison.Ordinal);
    }

    [Fact]
    public void The_probe_asks_the_path_of_the_probe_when_the_address_names_nothing_but_slashes()
    {
        // An address that names nothing but slashes names no path: the probe asks the
        // path of the probe.
        Assert.Equal(
            $"http://localhost:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf(["http://localhost:8080//"], string.Empty));
    }

    [Fact]
    public void The_probe_asks_the_port_of_the_deployment_when_it_names_ports()
    {
        // A deployment may name the ports the portal listens on and not the addresses.
        var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");

        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", null);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", "8099");

            Assert.Equal(
                $"http://localhost:8099{HealthProbe.HealthPath}",
                HealthProbe.AddressOf([]));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", urls);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", ports);
        }
    }

    [Fact]
    public async Task The_probe_refuses_an_address_it_cannot_ask()
    {
        // A file is not a thing the probe can ask: the answer of the probe is the exit
        // code of the process, and a failure is a failure.
        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            ["file:///etc/passwd"],
            CancellationToken.None,
            reasons,
            "http://localhost:8080");

        Assert.Equal(1, code);

        // The address that was named is the one that is refused, and it is not dropped in
        // favour of the address of the deployment.
        var said = reasons.ToString();

        Assert.Contains("file:///etc/passwd", said, StringComparison.Ordinal);
        Assert.DoesNotContain("http://localhost:8080", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_not_alive_when_the_address_is_not_one_it_can_ask()
    {
        // A scheme the client does not know is not asked at all.
        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            [],
            CancellationToken.None,
            reasons,
            "ftp://example");

        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_not_alive_when_the_address_cannot_be_read()
    {
        // A port that is not a number is an address that cannot be read.
        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            [],
            CancellationToken.None,
            reasons,
            "http://localhost:abc");

        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_not_alive_when_the_address_is_not_absolute()
    {
        // An address without a scheme is not one the client can ask at all.
        using var reasons = new StringWriter();

        var code = await HealthProbe.RunAsync(
            [],
            CancellationToken.None,
            reasons,
            "localhost");

        Assert.Equal(1, code);
    }

    [Fact]
    public async Task The_probe_says_the_portal_is_not_alive_when_the_caller_stops_waiting()
    {
        // The caller of the probe is gone: the answer of the probe is the exit code of
        // the process, and a portal that did not answer in time is not alive.
        using var cancelled = new CancellationTokenSource();

        await cancelled.CancelAsync();

        var code = await HealthProbe.RunAsync(
            [$"http://localhost:{FreePort()}{HealthProbe.HealthPath}"],
            cancelled.Token);

        Assert.Equal(1, code);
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
            $"http://localhost:8080{HealthProbe.HealthPath}?x=a+b",
            HealthProbe.AddressOf(["http://+:8080/?x=a+b"], string.Empty));
    }

    [Fact]
    public void The_probe_rewrites_the_host_of_a_named_address_and_keeps_the_name_of_a_user()
    {
        // The name of a user is not a part of the host: the wildcard behind it is
        // rewritten and the name is carried over as it is.
        Assert.Equal(
            $"http://user:pass@localhost:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf(["http://user:pass@+:8080"], string.Empty));
    }

    [Fact]
    public void The_probe_reads_an_address_of_an_ipv6_literal()
    {
        // The wildcard of an IPv6 literal is the host itself; an address that names a
        // host of its own is carried over as it is.
        Assert.Equal(
            $"http://localhost:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf(["http://[::]:8080"], string.Empty));

        Assert.Equal(
            $"http://[::1]:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf(["http://[::1]:8080"], string.Empty));

        // An address of an IPv6 literal that is not in brackets is the host as it is.
        Assert.Equal(
            $"http://::1:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf(["http://::1:8080"], string.Empty));
    }

    [Fact]
    public void The_probe_takes_the_first_of_several_addresses()
    {
        // A deployment that names several addresses names them with a ';' between them,
        // and the probe asks the first of them.
        Assert.Equal(
            $"http://localhost:8080{HealthProbe.HealthPath}",
            HealthProbe.AddressOf(["http://+:8080;http://+:8081"], string.Empty));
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

    private static async Task AnsweringAsync(HttpListener listener, string answer, int statusCode = 200, string? location = null)
    {
        var context = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(30));

        context.Response.StatusCode = statusCode;

        if (location is not null)
        {
            context.Response.Headers.Add("Location", location);
        }

        var bytes = System.Text.Encoding.UTF8.GetBytes(answer);

        context.Response.ContentType = "text/plain";
        context.Response.ContentLength64 = bytes.Length;

        await context.Response.OutputStream.WriteAsync(bytes);

        context.Response.Close();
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
