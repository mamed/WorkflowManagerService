namespace WorkflowManager.ArchTests;

/// <summary>
/// The two probes of the two containers: each host owns the probe of its own container,
/// and the two of them read an address the same way.
/// </summary>
/// <remarks>
/// The probes live in two assemblies that do not know each other - the portal may not
/// reference the platform - so the rule that they agree is held by a test that sees
/// both of them. Without it the two readings drift apart, and a container of one of the
/// hosts asks an address that the other one would read differently.
/// </remarks>
public class HealthProbeAgreementTests
{
    private static readonly string[] Addresses =
    [
        "http://+:8080",
        "http://*:8080",
        "http://0.0.0.0:8080",
        "http://[::]:8080",
        "http://localhost:8080",
        "https://localhost:8443",
        "HTTP://localhost:8080",
        "http://user:pass@+:8080",
        "http://[::1]:8080",
        "http://::1:8080",
        "http://+:8080/a+b",
        "http://+:8080/path/",
        "http://+:8080?x=a+b",
        "http://+:8080/path?x=a+b",
        "http://+:8080;http://+:8081",
        "http://+:8080/#fragment",
    ];

    [Fact]
    public void The_two_probes_read_an_address_the_same_way()
    {
        foreach (var address in Addresses)
        {
            var platform = WorkflowManager.Service.Api.Health.HealthProbe.AddressOf([address], string.Empty);
            var portal = WorkflowManager.UI.Web.Health.HealthProbe.AddressOf([address], string.Empty);

            var (platformAuthority, platformPath, platformQuery) = ShapeOf(platform);
            var (portalAuthority, portalPath, portalQuery) = ShapeOf(portal);

            Assert.Equal(platformAuthority, portalAuthority);
            Assert.Equal(platformQuery, portalQuery);

            // A named path is carried over by both of them; a path that names none is
            // the path of the probe of each host, and the two of them ask their own.
            var named = PathOf(address);

            if (named.Length == 0)
            {
                Assert.Equal(WorkflowManager.Service.Api.Health.HealthProbe.ReadyPath, platformPath);
                Assert.Equal(WorkflowManager.UI.Web.Health.HealthProbe.HealthPath, portalPath);
            }
            else
            {
                Assert.Equal(named, platformPath);
                Assert.Equal(named, portalPath);
            }
        }
    }

    private static readonly string[] RefusedAddresses =
    [
        "file:///etc/passwd",
        "ftp://example.com/host",
        "http://",
    ];

    [Fact]
    public void The_two_probes_refuse_the_same_addresses()
    {
        // The refusal of an address the probe cannot ask is part of the reading of an
        // address: the two of them refuse the same ones, and neither of them drops the
        // address in favour of the address of the deployment.
        foreach (var address in RefusedAddresses)
        {
            var platform = Record.Exception(
                () => WorkflowManager.Service.Api.Health.HealthProbe.AddressOf([address], string.Empty));

            var portal = Record.Exception(
                () => WorkflowManager.UI.Web.Health.HealthProbe.AddressOf([address], string.Empty));

            Assert.NotNull(platform);
            Assert.NotNull(portal);

            Assert.IsType<NotSupportedException>(platform);
            Assert.IsType<NotSupportedException>(portal);

            // The reason of the refusal is the same on both sides: the address that was
            // named, and the reason it was refused.
            Assert.Contains(address, platform.Message, StringComparison.Ordinal);
            Assert.Equal(platform.Message, portal.Message, StringComparer.Ordinal);
        }
    }

    [Fact]
    public void The_two_probes_read_the_ports_of_the_deployment_the_same_way()
    {
        // A deployment may name the ports the service listens on and not the addresses,
        // and the two probes read them the same way.
        var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");

        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", null);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", "8099;8100");

            var platform = WorkflowManager.Service.Api.Health.HealthProbe.AddressOf([]);
            var portal = WorkflowManager.UI.Web.Health.HealthProbe.AddressOf([]);

            Assert.Equal($"http://localhost:8099{WorkflowManager.Service.Api.Health.HealthProbe.ReadyPath}", platform);
            Assert.Equal($"http://localhost:8099{WorkflowManager.UI.Web.Health.HealthProbe.HealthPath}", portal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", urls);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", ports);
        }
    }

    [Fact]
    public void The_two_probes_read_the_same_budget_of_the_answer()
    {
        // The budget of the answer and the bound of the body are the two numbers that
        // decide what the probe may read: the two probes read them the same way.
        Assert.Equal(
            WorkflowManager.Service.Api.Health.HealthProbe.MaxBodyBytes,
            WorkflowManager.UI.Web.Health.HealthProbe.MaxBodyBytes);

        Assert.Equal(
            WorkflowManager.Service.Api.Health.HealthProbe.TimeoutSeconds,
            WorkflowManager.UI.Web.Health.HealthProbe.TimeoutSeconds);
    }

    [Fact]
    public void The_two_probes_refuse_the_same_values_of_the_deployment()
    {
        // A value of the deployment that the probe cannot ask is refused by both of them,
        // and the refusal says the same thing on both sides.
        var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
        var ports = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");

        try
        {
            foreach (var (variable, value) in new[]
            {
                ("ASPNETCORE_URLS", "   "),
                ("ASPNETCORE_HTTP_PORTS", "not a port"),
                ("ASPNETCORE_HTTP_PORTS", "70000"),
            })
            {
                Environment.SetEnvironmentVariable("ASPNETCORE_URLS", null);
                Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", null);

                Environment.SetEnvironmentVariable(variable, value);

                var platform = Record.Exception(
                    () => WorkflowManager.Service.Api.Health.HealthProbe.AddressOf([]));

                var portal = Record.Exception(
                    () => WorkflowManager.UI.Web.Health.HealthProbe.AddressOf([]));

                Assert.NotNull(platform);
                Assert.NotNull(portal);

                Assert.IsType<NotSupportedException>(platform);
                Assert.IsType<NotSupportedException>(portal);

                Assert.Equal(platform.Message, portal.Message, StringComparer.Ordinal);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", urls);
            Environment.SetEnvironmentVariable("ASPNETCORE_HTTP_PORTS", ports);
        }
    }

    [Fact]
    public void The_two_probes_fall_back_to_the_same_address_of_the_deployment()
    {
        // An argument that names no address at all is not an address: the probe asks the
        // address of the deployment, and the two of them read it the same way.
        foreach (var argument in new[] { "localhost", "--healthcheck" })
        {
            var platform = WorkflowManager.Service.Api.Health.HealthProbe.AddressOf([argument], "http://+:8080");
            var portal = WorkflowManager.UI.Web.Health.HealthProbe.AddressOf([argument], "http://+:8080");

            var (platformAuthority, platformPath, platformQuery) = ShapeOf(platform);
            var (portalAuthority, portalPath, portalQuery) = ShapeOf(portal);

            Assert.Equal(platformAuthority, portalAuthority);
            Assert.Equal(platformQuery, portalQuery);

            // Each host asks its own path: the fallback carries the address of the
            // deployment and not the path of the probe of the other one.
            Assert.Equal(WorkflowManager.Service.Api.Health.HealthProbe.ReadyPath, platformPath);
            Assert.Equal(WorkflowManager.UI.Web.Health.HealthProbe.HealthPath, portalPath);
        }
    }

    /// <summary>
    /// The path that the address names, without the slash at its end.
    /// </summary>
    private static string PathOf(string address)
    {
        // A deployment that names several addresses names them with a ';' between them,
        // and the probe asks the first of them.
        var first = address.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? address;

        var schemeEnd = first.IndexOf("://", StringComparison.Ordinal);

        if (schemeEnd < 0)
        {
            return string.Empty;
        }

        var rest = first[(schemeEnd + 3)..];

        var authorityEnd = rest.IndexOfAny(['/', '?', '#']);

        if (authorityEnd < 0)
        {
            return string.Empty;
        }

        var path = rest[authorityEnd..];

        var queryStart = path.IndexOfAny(['?', '#']);

        if (queryStart >= 0)
        {
            path = path[..queryStart];
        }

        return path.TrimEnd('/');
    }

    /// <summary>
    /// The authority, the path and the query of an address, read in parts.
    /// </summary>
    private static (string Authority, string Path, string Query) ShapeOf(string address)
    {
        var schemeEnd = address.IndexOf("://", StringComparison.Ordinal);

        if (schemeEnd < 0)
        {
            return (address, string.Empty, string.Empty);
        }

        var rest = address[(schemeEnd + 3)..];

        var authorityEnd = rest.IndexOfAny(['/', '?', '#']);

        var authority = authorityEnd >= 0 ? rest[..authorityEnd] : rest;

        var tail = authorityEnd >= 0 ? rest[authorityEnd..] : string.Empty;

        var queryStart = tail.IndexOfAny(['?', '#']);

        var path = queryStart >= 0 ? tail[..queryStart] : tail;

        var query = queryStart >= 0 ? tail[queryStart..] : string.Empty;

        return (authority, path, query);
    }
}
