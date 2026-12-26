namespace WorkflowManager.Core.Security;

/// <summary>
/// The version of a record that the administration changes.
/// </summary>
/// <remarks>
/// The version is the token of a compare-and-set: it grows with every change of the
/// record, and the caller sends it back in the <c>If-Match</c> header. A write that
/// carries a version that is not the one of the row changes no row, and the caller is
/// told that the record moved on under its hand.
/// </remarks>
public static class RecordVersion
{
    /// <summary>The version of a record that was never changed.</summary>
    public const int Initial = 1;

    /// <summary>
    /// The version that follows the given one: a record changes by taking the next
    /// version, and the caller that read the record wrote against the one it read.
    /// </summary>
    public static int Next(int version) => version + 1;
}
