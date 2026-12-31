namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The lease of the single active dispatcher of the engine.
/// </summary>
/// <remarks>
/// The engine is dispatched by more than one worker when the deployment runs more than one
/// replica. Only one of them may dispatch at a time: the one that holds the lease. The
/// lease is a row with an expiry - the holder renews it with a heartbeat while it
/// dispatches, and the lease expires when the heartbeat stops. A worker that dies leaves
/// the lease behind, and the lease is taken by another worker when it expires, so the
/// dispatch is not lost with the worker that died.
/// <para>
/// The lease is what makes the dispatcher single active. The fence of the resource is what
/// makes the writes of a dispatcher that lost the lease safe: its late write carries the
/// token of the lease it thought it held, and the resource refuses it because the fence is
/// above that token.
/// </para>
/// </remarks>
public interface IDispatcherLease
{
    /// <summary>
    /// Takes the lease of the dispatch, when the lease is free.
    /// </summary>
    /// <remarks>
    /// The lease is taken when it is not there, when it expired, or when the holder that
    /// asks for it is the holder that is already there. A lease that another worker holds
    /// and that has not expired is not taken: the worker that asks for it does not
    /// dispatch, and the dispatch is left to the worker that holds the lease.
    /// </remarks>
    /// <param name="leaseKey">The dispatch the lease is taken on.</param>
    /// <param name="holder">The worker that takes the lease.</param>
    /// <param name="lease">How long the lease is held before it expires.</param>
    /// <param name="now">The moment the lease is taken at.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    /// <returns>True when the lease is taken; false when another worker holds it.</returns>
    Task<bool> TryAcquireAsync(
        string leaseKey,
        string holder,
        TimeSpan lease,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Renews the lease - the heartbeat of the worker that holds it.
    /// </summary>
    /// <remarks>
    /// The renewal moves the expiry forward, so a worker that is still dispatching keeps
    /// the lease. A worker that stopped dispatching does not renew, and the lease expires.
    /// The renewal only moves the lease of the holder that asks for it: a worker that lost
    /// the lease does not renew it.
    /// </remarks>
    /// <param name="leaseKey">The dispatch the lease belongs to.</param>
    /// <param name="holder">The worker that renews the lease.</param>
    /// <param name="lease">How long the lease is renewed for.</param>
    /// <param name="now">The moment the lease is renewed at.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    /// <returns>True when the lease is renewed; false when the holder no longer holds it.</returns>
    Task<bool> RenewAsync(
        string leaseKey,
        string holder,
        TimeSpan lease,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Releases the lease, so another worker can take it at once.
    /// </summary>
    /// <remarks>
    /// The release only releases the lease of the holder that asks for it: a worker that
    /// lost the lease does not release it.
    /// </remarks>
    /// <param name="leaseKey">The dispatch the lease belongs to.</param>
    /// <param name="holder">The worker that releases the lease.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    Task ReleaseAsync(
        string leaseKey,
        string holder,
        CancellationToken cancellationToken);
}
