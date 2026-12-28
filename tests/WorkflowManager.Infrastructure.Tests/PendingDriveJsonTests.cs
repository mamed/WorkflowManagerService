using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The drive of the engine is carried by a column of JSON: a column that cannot be read
/// is a visible error and not a drive that nobody sees any more.
/// </summary>
/// <remarks>
/// The drive is the record of a decision the platform committed and the engine did not
/// carry out. A malformed column that read as "no drive" would hide the decision from
/// <c>engine.sync</c> for ever: the workflow would wait for a step that is never coming
/// and nothing would say so.
/// </remarks>
public class PendingDriveJsonTests
{
    [Fact]
    public void A_column_that_is_empty_carries_no_drive()
    {
        Assert.Null(((string?)null).FromColumn());
        Assert.Null(string.Empty.FromColumn());
        Assert.Null("   ".FromColumn());
    }

    [Fact]
    public void A_drive_that_can_be_read_is_read()
    {
        var column = PendingEngineDrive.Stop("the gate was rejected", DateTimeOffset.UtcNow).ToColumn();

        var drive = column!.FromColumn();

        Assert.NotNull(drive);
        Assert.Equal(EngineDriveAction.Stop, drive!.Action);
        Assert.Equal("the gate was rejected", drive.Reason);
    }

    [Fact]
    public void A_column_that_cannot_be_read_raises_an_error()
    {
        var failure = Assert.Throws<InvalidOperationException>(() => "{ not json".FromColumn());

        // The error names the column and keeps the failure of the reader with it.
        Assert.Contains("PendingDrive", failure.Message, StringComparison.Ordinal);
        Assert.NotNull(failure.InnerException);
    }
}
