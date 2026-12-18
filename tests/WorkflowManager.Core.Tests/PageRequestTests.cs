using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The page of a list: the bounds of the platform live in one place, so every list is
/// read the same way.
/// </summary>
public class PageRequestTests
{
    [Fact]
    public void The_first_page_is_the_page_number_one()
    {
        var page = new PageRequest(PageRequest.FirstPageNumber, 50);

        Assert.Equal(1, page.PageNumber);
        Assert.Equal(50, page.PageSize);
        Assert.Equal(0, page.Offset);
    }

    [Fact]
    public void A_page_number_below_one_is_the_first_page()
    {
        Assert.Equal(1, new PageRequest(0, 50).PageNumber);
        Assert.Equal(1, new PageRequest(-7, 50).PageNumber);
        Assert.Equal(0, new PageRequest(-7, 50).Offset);
    }

    [Fact]
    public void A_page_size_that_is_too_large_is_capped()
    {
        var page = new PageRequest(1, 100_000);

        Assert.Equal(PageRequest.MaxPageSize, page.PageSize);
        Assert.Equal(200, page.PageSize);
    }

    [Fact]
    public void A_page_size_below_one_is_the_smallest_page()
    {
        Assert.Equal(1, new PageRequest(1, 0).PageSize);
        Assert.Equal(1, new PageRequest(1, -20).PageSize);
    }

    [Fact]
    public void The_offset_of_a_page_is_the_number_of_rows_before_it()
    {
        Assert.Equal(50, new PageRequest(2, 50).Offset);
        Assert.Equal(100, new PageRequest(3, 50).Offset);
    }

    [Fact]
    public void The_offset_of_a_page_number_at_the_top_of_the_range_does_not_overflow()
    {
        var page = new PageRequest(int.MaxValue, PageRequest.MaxPageSize);

        // An overflow would turn the offset into a negative number, and a negative offset
        // reads the first rows of the table instead of none.
        Assert.True(page.Offset >= 0);
        Assert.Equal(int.MaxValue, page.Offset);
    }
}
