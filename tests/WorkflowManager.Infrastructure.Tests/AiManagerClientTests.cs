using System.Net;
using System.Text;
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

    private sealed class RecordingHandler(string response, HttpStatusCode status = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(status)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json"),
            };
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
