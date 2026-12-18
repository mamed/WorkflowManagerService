using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The AI Manager the tests of the service talk to. The platform asks it for an
/// evaluation and interprets the answer; the answer of the test host is a fixed one.
/// </summary>
public sealed class FakeAiManagerClient : IAiManagerClient
{
    /// <summary>The answer the AI Manager gives when the test did not say otherwise.</summary>
    public static readonly AiEvaluationResult DefaultAnswer =
        new() { Succeeded = true, Output = "the invoice is within the limit", ModelId = "a-small-model" };

    /// <summary>The answer the AI Manager gives. A failure is reported in the answer.</summary>
    public AiEvaluationResult Answer { get; set; } = DefaultAnswer;

    public List<AiEvaluationRequest> Requests { get; } = [];

    /// <summary>
    /// Puts the fake back the way it was: the answer of a success and no request of the
    /// test before.
    /// </summary>
    /// <remarks>
    /// The fake is one for the whole assembly, so a test that changes the answer changes
    /// it for the tests that run after it. The order of the tests must not decide
    /// whether they pass.
    /// </remarks>
    public void Reset()
    {
        Answer = DefaultAnswer;
        Requests.Clear();
    }

    public Task<AiEvaluationResult> EvaluateAsync(AiEvaluationRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);

        return Task.FromResult(Answer);
    }
}
