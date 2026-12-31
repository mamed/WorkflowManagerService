namespace WorkflowManager.Infrastructure.Persistence.Entities;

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
public sealed class DispatchLeaseEntity
{
    /// <summary>The key of the lease. One lease per dispatch.</summary>
    public string LeaseKey { get; set; } = string.Empty;

    /// <summary>
    /// The worker that holds the lease. It renews the lease with a heartbeat while it
    /// dispatches, and it releases the lease when it is done.
    /// </summary>
    public string Holder { get; set; } = string.Empty;

    /// <summary>
    /// The moment the lease expires. The holder renews it before this moment; a lease that
    /// is past this moment is free, and another worker takes it.
    /// </summary>
    public DateTimeOffset ExpiresAtUtc { get; set; }
}
