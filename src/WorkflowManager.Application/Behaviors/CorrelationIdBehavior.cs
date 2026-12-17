using WorkflowManager.Application.Requests;

namespace WorkflowManager.Application.Behaviors;

/// <summary>
/// Guarantees that every request carries a correlation id, so audit records, domain events
/// and log entries of one business operation can be tied together.
/// </summary>
public sealed class CorrelationIdBehavior<TRequest, TResponse>(IActorContext actorContext)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public int Order => 10;

    public Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(actorContext.CorrelationId))
        {
            actorContext.CorrelationId = Guid.NewGuid().ToString("N");
        }

        return next(cancellationToken);
    }
}
