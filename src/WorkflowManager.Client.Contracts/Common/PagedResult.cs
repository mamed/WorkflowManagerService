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

    public bool HasMore => (PageNumber * PageSize) < TotalCount;
}
