using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using WorkflowManager.UI.Web.Services;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// The token the portal sends to the platform: the one of the signed-in user comes first,
/// and the development token is a convenience of development only.
/// </summary>
public class BearerTokenHandlerTests
{
    [Fact]
    public async Task A_deployment_sends_no_development_token()
    {
        var (handler, _) = CreateHandler(Environments.Production, "a-development-token");

        var request = await SendAsync(handler);

        Assert.Null(request.Headers.Authorization);
    }

    [Fact]
    public async Task Development_sends_the_development_token()
    {
        var (handler, _) = CreateHandler(Environments.Development, "a-development-token");

        var request = await SendAsync(handler);

        Assert.Equal("Bearer a-development-token", request.Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task The_token_of_the_signed_in_user_comes_first()
    {
        var (handler, tokenProvider) = CreateHandler(Environments.Development, "a-development-token");
        tokenProvider.Set("the-token-of-the-user");

        var request = await SendAsync(handler);

        Assert.Equal("Bearer the-token-of-the-user", request.Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task The_token_of_the_circuit_is_sent_in_a_deployment()
    {
        var (handler, tokenProvider) = CreateHandler(Environments.Production, "a-development-token");
        tokenProvider.Set("the-token-of-the-user");

        var request = await SendAsync(handler);

        Assert.Equal("Bearer the-token-of-the-user", request.Headers.Authorization?.ToString());
    }

    private static (BearerTokenHandler Handler, CircuitTokenProvider TokenProvider) CreateHandler(
        string environmentName,
        string? developmentToken)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:DevelopmentToken"] = developmentToken,
            })
            .Build();

        var tokenProvider = new CircuitTokenProvider();

        var handler = new BearerTokenHandler(
            tokenProvider,
            new HttpContextAccessor(),
            configuration,
            new TestHostEnvironment(environmentName))
        {
            InnerHandler = new CapturingHandler(),
        };

        return (handler, tokenProvider);
    }

    private static async Task<HttpRequestMessage> SendAsync(BearerTokenHandler handler)
    {
        // The handler is invoked the way the pipeline invokes it.
        var invoker = new HttpMessageInvoker(handler);

        await invoker.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "https://platform.test/api/v1/audit"),
            CancellationToken.None);

        var captured = ((CapturingHandler)handler.InnerHandler!).Request;

        Assert.NotNull(captured);

        return captured!;
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "WorkflowManager.UI.Web.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
