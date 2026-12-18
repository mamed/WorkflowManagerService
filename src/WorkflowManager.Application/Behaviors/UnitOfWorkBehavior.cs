using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Behaviors;

/// <summary>
/// Commits the request's changes after the handler succeeded. The repositories track
/// changes but never commit, so the state change, the audit record and the outbox message
/// of one request share a single transaction.
/// </summary>
/// <remarks>
/// The behavior is the innermost one of the pipeline: the handler runs inside it, and the
/// commit happens right after the handler succeeded. A request that does not go through -
/// the handler threw, or the commit was refused - undoes the work that was done outside
/// the transaction, so nothing is left waiting for a step that is not coming.
/// </remarks>
public sealed class UnitOfWorkBehavior<TRequest, TResponse>(
    IUnitOfWork unitOfWork,
    RequestCompensation compensation)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public int Order => 40;

    public async Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await next(cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);

            // The request is committed: there is nothing to undo. The compensation lives in
            // the scope of the request, and a scope may serve more than one request - a
            // compensation of a committed request must not run for a later request that
            // fails in the same scope.
            compensation.Clear();

            return response;
        }
        catch (Exception failure)
        {
            // The request did not go through: the work that was done outside the
            // platform's transaction is undone. A compensation that fails does not hide
            // the failure of the request: both are reported.
            try
            {
                await compensation.RunAsync();
            }
            catch (Exception cleanupFailure)
            {
                throw new AggregateException(failure, cleanupFailure);
            }

            throw;
        }
    }
}
