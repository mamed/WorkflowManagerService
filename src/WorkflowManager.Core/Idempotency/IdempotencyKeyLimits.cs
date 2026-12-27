namespace WorkflowManager.Core.Idempotency;

/// <summary>
/// The rule of the key of the write (D11).
/// </summary>
/// <remarks>
/// The key of the write is required on every write, and it is bounded. The bound lives
/// here and in no other place: the requests of the house carry the rule, and a copy of
/// it is a copy that drifts.
/// </remarks>
public static class IdempotencyKeyLimits
{
    /// <summary>The most characters of the key of a write.</summary>
    public const int MaxLength = 128;
}
