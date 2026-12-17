using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The AI Manager the tests of the service talk to. The platform asks it for an
/// evaluation and interprets the answer; the answer of the test host is a fixed one.
/// </summary>
public sealed class FakeAiManagerClient : IAiManagerClient
{
    /// <summary>The answer the AI Manager gives. A failure is reported in the answer.</summary>
    public AiEvaluationResult Answer { get; set; } =
        new() { Succeeded = true, Output = "the invoice is within the limit", ModelId = "a-small-model" };

    public List<AiEvaluationRequest> Requests { get; } = [];

    public Task<AiEvaluationResult> EvaluateAsync(AiEvaluationRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);

        return Task.FromResult(Answer);
    }
}
