namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// A page of a list: the page number starts at 1 and the size of a page is bounded.
/// </summary>
/// <remarks>
/// The bounds live here and not in the callers, so every list of the platform is read the
/// same way: a page number below 1 is the first page, a page size outside the bounds is
/// brought inside them, and the offset is computed in 64 bits - a page number at the top
/// of the range times a page of two hundred does not fit in an int, and a query that
/// overflows reads rows the caller did not ask for.
/// </remarks>
public sealed record PageRequest
{
    /// <summary>The number of the first page.</summary>
    public const int FirstPageNumber = 1;

    /// <summary>The size of a page when the caller does not ask for one.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>The largest page the platform serves.</summary>
    public const int MaxPageSize = 200;

    /// <summary>
    /// A page of the given size. Both values are brought inside the bounds of the platform.
    /// </summary>
    public PageRequest(int pageNumber, int pageSize)
    {
        PageNumber = pageNumber < FirstPageNumber ? FirstPageNumber : pageNumber;
        PageSize = pageSize switch
        {
            < 1 => 1,
            > MaxPageSize => MaxPageSize,
            _ => pageSize,
        };
    }

    /// <summary>The number of the page, starting at 1.</summary>
    public int PageNumber { get; }

    /// <summary>The number of rows the page holds.</summary>
    public int PageSize { get; }

    /// <summary>
    /// The number of rows before the page starts.
    /// </summary>
    /// <remarks>
    /// The product is computed in 64 bits and then brought into the range a query takes,
    /// so a page number at the top of the range cannot overflow into a negative offset -
    /// and a negative offset would read the first rows of the table instead of none.
    /// </remarks>
    public int Offset => (int)Math.Min(((long)PageNumber - 1L) * PageSize, int.MaxValue);
}
