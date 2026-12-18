using System.Net.Http.Json;
using System.Text.Json;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Integrations;

/// <summary>
/// Calls the AI Manager Service over HTTP. The Workflow Manager asks for an evaluation and
/// interprets the answer; it never decides which model to use.
/// </summary>
public sealed class AiManagerClient(HttpClient httpClient) : IAiManagerClient
{
    private const string EvaluationsPath = "api/v1/evaluations";

    public async Task<AiEvaluationResult> EvaluateAsync(
        AiEvaluationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                EvaluationsPath,
                new AiManagerEvaluationRequest
                {
                    Prompt = request.Prompt,
                    TaskType = request.TaskType,
                    Context = request.Context,
                    CorrelationId = request.CorrelationId,
                },
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return new AiEvaluationResult
                {
                    Succeeded = false,
                    FailureReason = $"The AI Manager answered with status {(int)response.StatusCode}.",
                };
            }

            var result = await response.Content
                .ReadFromJsonAsync<AiManagerEvaluationResponse>(cancellationToken);

            if (result is null)
            {
                return new AiEvaluationResult
                {
                    Succeeded = false,
                    FailureReason = "The AI Manager returned an empty response.",
                };
            }

            return new AiEvaluationResult
            {
                Succeeded = result.Succeeded,
                Output = result.Output,
                ModelId = result.ModelId,
                FailureReason = result.FailureReason,
                Metadata = result.Metadata ?? new Dictionary<string, string?>(StringComparer.Ordinal),
            };
        }
        catch (HttpRequestException failure)
        {
            return new AiEvaluationResult
            {
                Succeeded = false,
                FailureReason = $"The AI Manager could not be reached: {failure.Message}",
            };
        }
        catch (JsonException)
        {
            // The answer of the AI Manager was not the shape the contract defines. The
            // reason of the failure stays with the platform: the caller learns that the
            // evaluation did not happen, and not how the other service is built.
            return new AiEvaluationResult
            {
                Succeeded = false,
                FailureReason = "The AI Manager answered with something that is not an evaluation.",
            };
        }
        catch (NotSupportedException)
        {
            return new AiEvaluationResult
            {
                Succeeded = false,
                FailureReason = "The AI Manager answered with something that is not an evaluation.",
            };
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new AiEvaluationResult
            {
                Succeeded = false,
                FailureReason = "The AI Manager did not answer in time.",
            };
        }
    }

    private sealed record AiManagerEvaluationRequest
    {
        public string Prompt { get; init; } = string.Empty;

        public string? TaskType { get; init; }

        public IReadOnlyDictionary<string, string?> Context { get; init; } =
            new Dictionary<string, string?>(StringComparer.Ordinal);

        public string CorrelationId { get; init; } = string.Empty;
    }

    private sealed record AiManagerEvaluationResponse
    {
        public bool Succeeded { get; init; }

        public string? Output { get; init; }

        public string? ModelId { get; init; }

        public string? FailureReason { get; init; }

        public IReadOnlyDictionary<string, string?>? Metadata { get; init; }
    }
}
