namespace WorkflowManager.Core.Tasks;

/// <summary>
/// The decision that was taken on a stage of an approval.
/// </summary>
/// <remarks>
/// A stage that is <c>pending</c> was not decided yet. <c>approved</c> and
/// <c>rejected</c> are the two decisions that close it, and <c>returned</c> sends the
/// step back to the officer who holds the task instead of refusing it.
/// </remarks>
public enum ApprovalDecision
{
    /// <summary>The stage was not decided yet.</summary>
    Pending = 0,

    /// <summary>The stage was approved.</summary>
    Approved = 1,

    /// <summary>The stage was refused.</summary>
    Rejected = 2,

    /// <summary>The stage was sent back to the officer who holds the task.</summary>
    Returned = 3,
}

/// <summary>The names of the decisions of an approval, as the contract of the CMS carries them.</summary>
public static class ApprovalDecisions
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Returned = "returned";

    /// <summary>The decision, as the contract carries it.</summary>
    public static string ToWire(this ApprovalDecision decision) =>
        decision switch
        {
            ApprovalDecision.Pending => Pending,
            ApprovalDecision.Approved => Approved,
            ApprovalDecision.Rejected => Rejected,
            ApprovalDecision.Returned => Returned,
            _ => throw new ArgumentOutOfRangeException(
                nameof(decision),
                decision,
                "The decision of an approval is not known."),
        };

    /// <summary>
    /// Reads the decision out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out ApprovalDecision decision)
    {
        switch (value?.Trim())
        {
            case Pending:
                decision = ApprovalDecision.Pending;
                return true;
            case Approved:
                decision = ApprovalDecision.Approved;
                return true;
            case Rejected:
                decision = ApprovalDecision.Rejected;
                return true;
            case Returned:
                decision = ApprovalDecision.Returned;
                return true;
            default:
                decision = default;
                return false;
        }
    }
}
