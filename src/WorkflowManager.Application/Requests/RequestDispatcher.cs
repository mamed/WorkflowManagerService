using Microsoft.Extensions.DependencyInjection;

namespace WorkflowManager.Application.Requests;

/// <summary>
/// Resolves the handler and the behaviors for a request and runs them as a pipeline.
/// </summary>
public sealed class RequestDispatcher(IServiceProvider serviceProvider) : IRequestDispatcher
{
    public Task<TResponse> SendAsync<TRequest, TResponse>(
        TRequest request,
        CancellationToken cancellationToken)
        where TRequest : IRequest<TResponse>
    {
        ArgumentNullException.ThrowIfNull(request);

        var handler = serviceProvider.GetService<IRequestHandler<TRequest, TResponse>>()
            ?? throw new InvalidOperationException(
                $"No handler is registered for request type {typeof(TRequest).Name}.");

        var behaviors = serviceProvider
            .GetServices<IPipelineBehavior<TRequest, TResponse>>()
            .OrderBy(behavior => behavior.Order)
            .ToArray();

        return ExecuteAsync(request, handler, behaviors, cancellationToken);
    }

    private static async Task<TResponse> ExecuteAsync<TRequest, TResponse>(
        TRequest request,
        IRequestHandler<TRequest, TResponse> handler,
        IReadOnlyList<IPipelineBehavior<TRequest, TResponse>> behaviors,
        CancellationToken cancellationToken)
        where TRequest : IRequest<TResponse>
    {
        RequestHandlerDelegate<TRequest, TResponse> next = token => handler.HandleAsync(request, token);

        // Build from the innermost outwards so the first behavior ends up outermost.
        for (var index = behaviors.Count - 1; index >= 0; index--)
        {
            var behavior = behaviors[index];
            var inner = next;
            next = token => behavior.HandleAsync(request, inner, token);
        }

        return await next(cancellationToken);
    }
}
