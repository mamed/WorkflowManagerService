using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// The portal behind a proxy that ends TLS. The proxy says which scheme and which host
/// the client used, and the portal believes it: the address of the challenge of the
/// identity provider and the redirect of TLS are built from it.
/// </summary>
public class ProxyForwardingTests
{
    [Fact]
    public async Task The_challenge_of_the_identity_provider_carries_the_address_the_client_used()
    {
        using var identityProvider = new FakeIdentityProvider();
        using var factory = new PortalFactory(identityProvider.Authority);

        // The challenge answers with a redirect to the identity provider, and the test
        // reads it instead of following it.
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var response = await client.SendAsync(Request("/auth/login"));

        var location = response.Headers.Location;

        Assert.NotNull(location);

        // The redirect of the challenge is the address of the callback, and the client
        // comes back to the address it used - not to the address of the container.
        var redirectUri = QueryValueOf(location.Query, "redirect_uri");

        Assert.NotNull(redirectUri);
        Assert.Equal("https://portal.example.com/signin-oidc", redirectUri);
    }

    [Fact]
    public async Task A_client_that_is_already_on_https_is_not_asked_to_use_it_again()
    {
        using var identityProvider = new FakeIdentityProvider();
        using var factory = new PortalFactory(identityProvider.Authority);

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

        var response = await client.SendAsync(Request("/auth/login"));

        // The portal knows the scheme of the request, so it does not send a client that
        // is already on https back to https: the answer is the challenge of the identity
        // provider and not a redirect to the same address over TLS.
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Contains("/authorize", response.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
    }

    /// <summary>
    /// The request of a client that came through the proxy.
    /// </summary>
    private static HttpRequestMessage Request(string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);

        // The proxy ends TLS and says so.
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-Host", "portal.example.com");

        return request;
    }

    /// <summary>
    /// The value of a parameter of a query.
    /// </summary>
    private static string? QueryValueOf(string query, string name)
    {
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);

            if (parts.Length == 2 && Uri.UnescapeDataString(parts[0]) == name)
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }

        return null;
    }

    /// <summary>
    /// The portal, hosted in memory, with an identity provider of its own.
    /// </summary>
    private sealed class PortalFactory(string authority) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");

            builder.UseSetting("Authentication:Authority", authority);
            builder.UseSetting("Authentication:ClientId", "the-portal");

            // The identity provider of the test speaks plain HTTP: the metadata of an
            // authority that does not use TLS is only read when the deployment says so.
            builder.UseSetting("Authentication:RequireHttpsMetadata", "false");

            // The port of TLS is named, so the redirect of the middleware is a decision
            // and not a warning.
            builder.ConfigureServices(services =>
                services.Configure<HttpsRedirectionOptions>(options => options.HttpsPort = 443));
        }
    }

    /// <summary>
    /// An identity provider that answers with the document of its configuration and
    /// nothing else: the portal only reads it when it builds its challenge.
    /// </summary>
    private sealed class FakeIdentityProvider : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Task _loop;

        public FakeIdentityProvider()
        {
            var port = FreePort();

            Authority = $"http://localhost:{port}";

            _listener.Prefixes.Add($"{Authority}/");
            _listener.Start();

            _loop = Task.Run(ListenAsync);
        }

        public string Authority { get; }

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

                var document = context.Request.Url?.AbsolutePath == "/jwks"
                    ? """{"keys": []}"""
                    : $$"""
                    {
                      "issuer": "{{Authority}}",
                      "authorization_endpoint": "{{Authority}}/authorize",
                      "token_endpoint": "{{Authority}}/token",
                      "jwks_uri": "{{Authority}}/jwks",
                      "end_session_endpoint": "{{Authority}}/logout",
                      "response_types_supported": ["code"],
                      "subject_types_supported": ["public"],
                      "id_token_signing_alg_values_supported": ["RS256"],
                      "scopes_supported": ["openid", "profile", "email", "offline_access"],
                      "code_challenge_methods_supported": ["S256"]
                    }
                    """;

                var bytes = Encoding.UTF8.GetBytes(document);

                context.Response.ContentType = "application/json";
                context.Response.StatusCode = 200;
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes);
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
