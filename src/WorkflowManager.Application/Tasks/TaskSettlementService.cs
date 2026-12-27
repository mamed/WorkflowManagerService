using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Settles the task of a stage whose approval was decided.
/// </summary>
/// <remarks>
/// A task whose approval was **refused** waits for ever otherwise: the completion is
/// refused and nothing ends it. The settlement cancels the task, and the trail of the
/// request says who decided and what was decided.
/// <para>
/// The settlement reads the stages of the task **as the handler has them** — the rows of
/// the store are not flushed until the end of the request, and a read of the store in the
/// middle of it reads the rows as they were before the decision.
/// </para>
/// </remarks>
public sealed class TaskSettlementService(ICmsTaskRepository tasks)
{
    /// <summary>
    /// Cancels the task of a stage whose approval was refused.
    /// </summary>
    /// <param name="step">The stage that was decided.</param>
    /// <param name="stages">
    /// The stages of the task, as the handler has them, with the decided stage among
    /// them.
    /// </param>
    /// <param name="now">The moment of the decision.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    public async Task SettleAsync(
        ApprovalStep step,
        IReadOnlyList<ApprovalStep> stages,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(stages);

        if (step.Decision != ApprovalDecision.Rejected)
        {
            // Only a refusal ends the task: an approval leaves it waiting for the work,
            // and a return sends the stage back.
            return;
        }

        var task = await tasks.FindAsync(step.TaskId, step.TenantId, cancellationToken);

        if (task is null || task.IsClosed)
        {
            // The task is gone, or it is over already: there is nothing to settle.
            return;
        }

        var rows = stages
            .Select(stage => stage.Id == step.Id ? step : stage)
            .Where(stage => stage.StageNo == step.StageNo)
            .ToArray();

        if (!ApprovalStages.IsRefused(rows))
        {
            // One refusal does not refuse a quorum: the quorum may still be collected.
            return;
        }

        // The approval of the task was refused: the work of the task was not approved,
        // and the task ends.
        task.Cancel(now);

        await tasks.SaveAsync(task, cancellationToken);
    }
}
