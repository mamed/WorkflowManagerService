using WorkflowManager.Application.Requests;

namespace WorkflowManager.Application.Behaviors;

/// <summary>
/// Rejects a request whose own validation reports a problem, before any state is touched.
/// </summary>
public sealed class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public int Order => 20;

    public Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is IValidatableRequest validatable)
        {
            var failures = validatable.Validate().ToArray();
            if (failures.Length > 0)
            {
                throw new ValidationException(failures);
            }
        }

        return next(cancellationToken);
    }
}
