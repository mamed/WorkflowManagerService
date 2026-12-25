namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The state of a correspondence in the lifecycle of Annex A.
/// </summary>
/// <remarks>
/// The names of the states are the ones of Annex A, and the domain owns them: the trail of
/// the platform names the state in the record of every transition, and a state that is
/// written in two ways is a state that cannot be counted.
/// </remarks>
public enum CorrespondenceState
{
    /// <summary>The item was created and carries a placeholder instead of a number.</summary>
    Draft,

    /// <summary>The item was submitted and waits for the signature of its holder.</summary>
    PendingSignature,

    /// <summary>The item is being worked on.</summary>
    InProgress,

    /// <summary>The item was signed.</summary>
    Signed,

    /// <summary>The item was sent and waits to be dispatched.</summary>
    Sent,

    /// <summary>The item was dispatched.</summary>
    Dispatched,

    /// <summary>The item was archived. Nothing is ever deleted.</summary>
    Archived,
}

/// <summary>The names of the states of a correspondence, as Annex A names them.</summary>
public static class CorrespondenceStates
{
    /// <summary>The name of the state of a draft.</summary>
    public const string Draft = "Draft";

    /// <summary>The name of the state of an item that waits for a signature.</summary>
    public const string PendingSignature = "PendingSignature";

    /// <summary>The name of the state of an item that is being worked on.</summary>
    public const string InProgress = "InProgress";

    /// <summary>The name of the state of a signed item.</summary>
    public const string Signed = "Signed";

    /// <summary>The name of the state of a sent item.</summary>
    public const string Sent = "Sent";

    /// <summary>The name of the state of a dispatched item.</summary>
    public const string Dispatched = "Dispatched";

    /// <summary>The name of the state of an archived item.</summary>
    public const string Archived = "Archived";

    /// <summary>The name of the state, as the trail of the platform carries it.</summary>
    public static string ToWire(this CorrespondenceState state) =>
        state switch
        {
            CorrespondenceState.Draft => Draft,
            CorrespondenceState.PendingSignature => PendingSignature,
            CorrespondenceState.InProgress => InProgress,
            CorrespondenceState.Signed => Signed,
            CorrespondenceState.Sent => Sent,
            CorrespondenceState.Dispatched => Dispatched,
            CorrespondenceState.Archived => Archived,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, "The state of a correspondence is not known."),
        };

    /// <summary>
    /// Reads the state of a correspondence out of the name the trail carries.
    /// </summary>
    public static bool TryParse(string? value, out CorrespondenceState state)
    {
        switch (value?.Trim())
        {
            case Draft:
                state = CorrespondenceState.Draft;
                return true;
            case PendingSignature:
                state = CorrespondenceState.PendingSignature;
                return true;
            case InProgress:
                state = CorrespondenceState.InProgress;
                return true;
            case Signed:
                state = CorrespondenceState.Signed;
                return true;
            case Sent:
                state = CorrespondenceState.Sent;
                return true;
            case Dispatched:
                state = CorrespondenceState.Dispatched;
                return true;
            case Archived:
                state = CorrespondenceState.Archived;
                return true;
            default:
                state = default;
                return false;
        }
    }
}
