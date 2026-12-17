namespace WorkflowManager.Client.Contracts.Common;

/// <summary>
/// A page of results. Page numbers start at 1.
/// </summary>
public sealed record PageRequest
{
    public int PageNumber { get; init; } = 1;

    public int PageSize { get; init; } = 50;

    /// <summary>
    /// The maximum page size the service accepts.
    /// </summary>
    public const int MaxPageSize = 500;
}
