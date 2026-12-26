namespace WorkflowManager.Core.Tasks;

/// <summary>
/// How a stage of an approval is decided.
/// </summary>
/// <remarks>
/// The four modes are the ones of the frozen baseline (D16). The mode says **who** may
/// decide the stage and **how many** of them have to:
/// <list type="bullet">
/// <item><c>sequential</c> — one officer decides the stage, and the stage after it opens
/// when this one is approved.</item>
/// <item><c>parallel</c> — several officers decide the stage at the same time, and the
/// stage passes when all of them approve.</item>
/// <item><c>quorum</c> — several officers decide the stage, and the stage passes when
/// the required count of them approve; one refusal does not refuse the stage.</item>
/// <item><c>conditional</c> — one officer decides the stage, and the stage only applies
/// to a task that is not of the default level: a task of the default level skips it.</item>
/// </list>
/// </remarks>
public enum ApprovalMode
{
    /// <summary>One officer decides the stage, and the next stage opens after it.</summary>
    Sequential = 0,

    /// <summary>Several officers decide the stage at the same time, and all of them have to approve.</summary>
    Parallel = 1,

    /// <summary>Several officers decide the stage, and the required count of them have to approve.</summary>
    Quorum = 2,

    /// <summary>One officer decides the stage, and the stage only applies to a task of a level above the default.</summary>
    Conditional = 3,
}

/// <summary>The names of the modes of an approval, as the contract of the CMS carries them.</summary>
public static class ApprovalModes
{
    public const string Sequential = "sequential";
    public const string Parallel = "parallel";
    public const string Quorum = "quorum";
    public const string Conditional = "conditional";

    /// <summary>The mode, as the contract carries it.</summary>
    public static string ToWire(this ApprovalMode mode) =>
        mode switch
        {
            ApprovalMode.Sequential => Sequential,
            ApprovalMode.Parallel => Parallel,
            ApprovalMode.Quorum => Quorum,
            ApprovalMode.Conditional => Conditional,
            _ => throw new ArgumentOutOfRangeException(
                nameof(mode),
                mode,
                "The mode of an approval is not known."),
        };

    /// <summary>
    /// Reads the mode out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out ApprovalMode mode)
    {
        switch (value?.Trim())
        {
            case Sequential:
                mode = ApprovalMode.Sequential;
                return true;
            case Parallel:
                mode = ApprovalMode.Parallel;
                return true;
            case Quorum:
                mode = ApprovalMode.Quorum;
                return true;
            case Conditional:
                mode = ApprovalMode.Conditional;
                return true;
            default:
                mode = default;
                return false;
        }
    }

    /// <summary>
    /// Whether a mode of an approval is decided by several officers at the same time.
    /// </summary>
    public static bool IsCollective(this ApprovalMode mode) =>
        mode is ApprovalMode.Parallel or ApprovalMode.Quorum;
}
