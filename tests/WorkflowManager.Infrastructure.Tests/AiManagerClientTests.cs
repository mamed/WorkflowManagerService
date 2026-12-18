using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure.Integrations;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The client of the AI Manager Service. The platform asks for an evaluation and
/// interprets the answer; it never decides which model to use.
/// </summary>
public class AiManagerClientTests
{
    [Fact]
    public async Task The_evaluation_is_asked_for_over_http()
    {
        var handler = new RecordingHandler(
            """
            {"succeeded":true,"output":"the invoice is within the limit","modelId":"a-small-model"}
            """);

        var client = new AiManagerClient(new HttpClient(handler) { BaseAddress = new Uri("http://ai-manager:5100/") });

        var result = await client.EvaluateAsync(
            new AiEvaluationRequest
            {
                Prompt = "Is this invoice within the limit?",
                TaskType = "classification",
                Context = new Dictionary<string, string?> { ["invoice"] = "1042" },
                CorrelationId = "corr-1",
            },
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("the invoice is within the limit", result.Output);
        Assert.Equal("a-small-model", result.ModelId);

        // The request carries what the platform knows, and it goes to the evaluations of
        // the AI Manager.
        Assert.Equal("/api/v1/evaluations", handler.RequestUri!.AbsolutePath);
        Assert.Contains("Is this invoice within the limit?", handler.Body!, StringComparison.Ordinal);
        Assert.Contains("classification", handler.Body!, StringComparison.Ordinal);
        Assert.Contains("corr-1", handler.Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failure_of_the_ai_manager_is_reported_in_the_result()
    {
        var handler = new RecordingHandler("""{"succeeded":false,"failureReason":"the model is not available"}""");

        var client = new AiManagerClient(new HttpClient(handler) { BaseAddress = new Uri("http://ai-manager:5100/") });

        var result = await client.EvaluateAsync(
            new AiEvaluationRequest { Prompt = "anything" },
            CancellationToken.None);

        // The answer is not thrown: a workflow step decides whether the failure is fatal.
        Assert.False(result.Succeeded);
        Assert.Equal("the model is not available", result.FailureReason);
    }

    [Fact]
    public async Task A_service_that_answers_with_an_error_is_reported_in_the_result()
    {
        var handler = new RecordingHandler("""{"message":"no"}""", HttpStatusCode.ServiceUnavailable);

        var client = new AiManagerClient(new HttpClient(handler) { BaseAddress = new Uri("http://ai-manager:5100/") });

        var result = await client.EvaluateAsync(
            new AiEvaluationRequest { Prompt = "anything" },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("503", result.FailureReason!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_service_that_cannot_be_reached_is_reported_in_the_result()
    {
        var client = new AiManagerClient(
            new HttpClient(new UnreachableHandler()) { BaseAddress = new Uri("http://ai-manager:5100/") });

        var result = await client.EvaluateAsync(
            new AiEvaluationRequest { Prompt = "anything" },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("could not be reached", result.FailureReason!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_service_that_answers_with_something_else_is_reported_in_the_result()
    {
        // The answer of the AI Manager is not the shape the contract defines.
        var handler = new RecordingHandler("<html>the service is behind a proxy</html>");

        var client = new AiManagerClient(new HttpClient(handler) { BaseAddress = new Uri("http://ai-manager:5100/") });

        var result = await client.EvaluateAsync(
            new AiEvaluationRequest { Prompt = "anything" },
            CancellationToken.None);

        // The failure is reported in the result, and it does not carry what the other
        // service answered: that is not the platform's business.
        Assert.False(result.Succeeded);
        Assert.DoesNotContain("proxy", result.FailureReason!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_credentials_of_the_deployment_are_sent_with_the_request()
    {
        var handler = new RecordingHandler("""{"succeeded":true,"output":"ok"}""");

        var services = new ServiceCollection();
        services.AddWorkflowManagerInfrastructure(
            "Host=localhost;Database=none;Username=none;Password=none",
            new AiManagerOptions
            {
                BaseAddress = "http://ai-manager:5100",
                ApiKey = "the-key-of-the-deployment",
                BearerToken = "the-token-of-the-deployment",
            });

        // The transport of the test answers instead of the AI Manager.
        services.AddHttpClient<AiManagerClient>()
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<AiManagerClient>();
        await client.EvaluateAsync(new AiEvaluationRequest { Prompt = "anything" }, CancellationToken.None);

        Assert.Equal("the-key-of-the-deployment", handler.ApiKey);
        Assert.Equal("Bearer the-token-of-the-deployment", handler.Authorization);
    }

    [Fact]
    public async Task A_service_that_does_not_answer_in_time_is_reported_in_the_result()
    {
        var handler = new SlowHandler();

        var client = new AiManagerClient(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://ai-manager:5100/"),
            Timeout = TimeSpan.FromMilliseconds(200),
        });

        var result = await client.EvaluateAsync(
            new AiEvaluationRequest { Prompt = "anything" },
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("in time", result.FailureReason!, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class RecordingHandler(string response, HttpStatusCode status = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        public string? Body { get; private set; }

        public string? ApiKey { get; private set; }

        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);

            request.Headers.TryGetValues("X-Api-Key", out var apiKey);
            ApiKey = apiKey?.FirstOrDefault();

            Authorization = request.Headers.Authorization?.ToString();

            return new HttpResponseMessage(status)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class UnreachableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new HttpRequestException("the service is down");
    }
}
