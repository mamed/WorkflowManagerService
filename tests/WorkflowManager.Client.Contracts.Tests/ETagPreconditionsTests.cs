using WorkflowManager.Client.Contracts.Common;

namespace WorkflowManager.Client.Contracts.Tests;

/// <summary>
/// The rule of the header of a precondition.
/// </summary>
/// <remarks>
/// The caller that writes the header and the service that reads it are two sides of the
/// same contract, and two rules would drift: the rule lives in the contracts and in one
/// place, and both sides read it.
/// </remarks>
public class ETagPreconditionsTests
{
    [Theory]
    [InlineData("\"abc\"", "abc")]
    [InlineData("abc", "abc")]
    [InlineData("W/\"abc\"", "abc")]
    [InlineData("  \"abc\"  ", "abc")]
    public void The_value_of_the_header_is_read_without_its_decoration(string sent, string expected)
    {
        Assert.Equal(expected, ETagPreconditions.Parse(sent));
    }

    [Fact]
    public void A_header_that_carries_nothing_is_no_precondition()
    {
        Assert.Null(ETagPreconditions.Parse(null));
        Assert.Null(ETagPreconditions.Parse(string.Empty));
        Assert.Null(ETagPreconditions.Parse("   "));
    }

    [Fact]
    public void The_value_of_the_header_is_written_quoted()
    {
        // The hash of the content is quoted, the way the header of a precondition is
        // written, and a caller that holds no hash sends no header at all.
        Assert.Equal("\"abc\"", ETagPreconditions.Format("abc"));
        Assert.Equal("\"abc\"", ETagPreconditions.Format("\"abc\""));
        Assert.Equal(string.Empty, ETagPreconditions.Format(null));
    }
}
