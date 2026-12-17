namespace WorkflowManager.Application.Requests;

/// <summary>
/// A request that produces <typeparamref name="TResponse"/>.
/// </summary>
public interface IRequest<out TResponse>;

/// <summary>
/// Handles one request type.
/// </summary>
public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// The rest of the pipeline, already bound to the handler. A behavior calls it to continue.
/// </summary>
public delegate Task<TResponse> RequestHandlerDelegate<TRequest, TResponse>(CancellationToken cancellationToken);

public interface IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <summary>Lower values wrap the handler further out.</summary>
    int Order { get; }

    Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken);
}

/// <summary>
/// Sends a request through the pipeline to its handler.
/// </summary>
public interface IRequestDispatcher
{
    Task<TResponse> SendAsync<TRequest, TResponse>(TRequest request, CancellationToken cancellationToken)
        where TRequest : IRequest<TResponse>;
}
