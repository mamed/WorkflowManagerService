namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// The monotonic fence of a resource: the token a lease holder writes under.
/// </summary>
/// <remarks>
/// A resource that more than one worker can act on carries a fence. The fence is a
/// counter that only grows: a worker that acquires the lease of the resource takes the
/// next value of the counter as its fencing token, and every write it makes carries that
/// token. A write is refused when the fence of the resource has moved past the token -
/// a newer lease has been acquired, and the worker that holds the old lease is stale.
/// <para>
/// The fence is what makes a failover safe. A worker whose lease expired and whose
/// connection dropped can still wake up and write; its write carries the token of the
/// lease it thought it held, and the resource refuses it because the fence is above that
/// token. The worker that holds the newer lease writes under the newer token, and its
/// write goes through.
/// </para>
/// </remarks>
public sealed class ResourceFenceEntity
{
    /// <summary>The resource the fence belongs to. One fence per resource.</summary>
    public string ResourceId { get; set; } = string.Empty;

    /// <summary>
    /// The value of the fence. It only grows: a lease acquisition takes the next value,
    /// and a write is refused when the fence is above the token the write carries.
    /// </summary>
    public long Fence { get; set; }
}
