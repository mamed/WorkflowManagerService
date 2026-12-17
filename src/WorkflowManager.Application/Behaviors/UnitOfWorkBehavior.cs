using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Application.Behaviors;

/// <summary>
/// Commits the request's changes after the handler succeeded. The repositories track
/// changes but never commit, so the state change, the audit record and the outbox message
/// of one request share a single transaction.
/// </summary>
public sealed class UnitOfWorkBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public int Order => 40;

    public async Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        var response = await next(cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
        return response;
    }
}
