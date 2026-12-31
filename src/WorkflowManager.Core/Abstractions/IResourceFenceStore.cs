namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The monotonic fence of the resources a lease is taken on.
/// </summary>
/// <remarks>
/// A resource that more than one worker can act on carries a fence: a counter that only
/// grows. A worker that takes the lease of the resource takes the next value of the
/// counter as its fencing token, and every write it makes carries that token. The store
/// refuses a write whose token the fence has moved past - a newer lease was taken, and
/// the worker that holds the old lease is stale.
/// <para>
/// The fence is what makes a failover safe. A worker whose lease expired and whose
/// connection dropped can still wake up and write; its write carries the token of the
/// lease it thought it held, and the store refuses it because the fence is above that
/// token. The worker that holds the newer lease writes under the newer token, and its
/// write goes through. The two never both go through.
/// </para>
/// </remarks>
public interface IResourceFenceStore
{
    /// <summary>
    /// Takes the lease on the resource: the fence is incremented atomically, and the new
    /// value is the fencing token the caller holds.
    /// </summary>
    /// <param name="resourceId">The resource the lease is taken on.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    /// <returns>The fencing token: the value of the fence after the increment.</returns>
    Task<long> AcquireAsync(string resourceId, CancellationToken cancellationToken);

    /// <summary>
    /// Performs the write under the token, and only while the token is not stale.
    /// </summary>
    /// <remarks>
    /// The write goes through when the fence of the resource is at most the token - the
    /// caller holds the current lease - and it is refused when the fence has moved past
    /// the token, because a newer lease was taken and the caller is stale. A refused
    /// write changes nothing: the fence is left where it is, and the write is not made.
    /// </remarks>
    /// <param name="resourceId">The resource the write is made on.</param>
    /// <param name="token">The fencing token the caller holds.</param>
    /// <param name="write">The write to perform when the token is not stale.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    /// <returns>True when the write went through; false when the token was stale.</returns>
    Task<bool> ExecuteFencedAsync(
        string resourceId,
        long token,
        Func<Task> write,
        CancellationToken cancellationToken);
}
