namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The scope of one item of a batch: a state of the store of its own.
/// </summary>
/// <remarks>
/// A batch that writes many items shares one state of the store, so a write that fails
/// leaves that state behind it and every item behind it fails with it. A scope of its
/// own per item keeps the failure of one item to that item.
/// </remarks>
public interface IJobItemScope : IAsyncDisposable
{
    /// <summary>
    /// The collaborator the item needs, taken from the scope.
    /// </summary>
    T Resolve<T>()
        where T : notnull;
}

/// <summary>
/// Creates the scope of one item of a batch.
/// </summary>
public interface IJobItemScopeFactory
{
    /// <summary>
    /// A scope for one item of the batch. The caller owns it and ends it when the item is
    /// done.
    /// </summary>
    IJobItemScope Create();
}
