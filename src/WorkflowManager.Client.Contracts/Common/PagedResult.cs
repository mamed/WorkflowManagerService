namespace WorkflowManager.Client.Contracts.Common;

/// <summary>
/// One page of results and the counters that go with it.
/// </summary>
public sealed record PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];

    public int PageNumber { get; init; } = 1;

    public int PageSize { get; init; } = 50;

    public int TotalCount { get; init; }

    /// <summary>
    /// Whether another page follows this one. The product is computed in 64 bits: a page
    /// number at the top of the range times a page of two hundred does not fit in an int.
    /// </summary>
    public bool HasMore => ((long)PageNumber * PageSize) < TotalCount;
}
