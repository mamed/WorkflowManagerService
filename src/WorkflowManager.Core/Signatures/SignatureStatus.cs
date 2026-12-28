namespace WorkflowManager.Core.Signatures;

/// <summary>
/// The state of a signature (D18).
/// </summary>
/// <remarks>
/// The vocabulary is the one of the contract of the web client: a signature waits for
/// its verification (<c>pending</c>), it holds (<c>valid</c>), it does not hold
/// (<c>invalid</c>), or the certificate behind it was taken back (<c>revoked</c>).
/// <para>
/// The state is a fact of the signature and it is written with the record of it: the
/// platform does not verify a signature and holds no trust chain of its own (D-2p is
/// owed by the owner of the plan), so the state it stores is the state the
/// backend-for-frontend established.
/// </para>
/// </remarks>
public enum SignatureStatus
{
    /// <summary>
    /// The state is not one of the four: a broken answer, and not the state of a
    /// signature.
    /// </summary>
    Unknown = 0,

    /// <summary>The signature waits for its verification.</summary>
    Pending,

    /// <summary>The signature holds.</summary>
    Valid,

    /// <summary>The signature does not hold.</summary>
    Invalid,

    /// <summary>The certificate behind the signature was taken back.</summary>
    Revoked,
}

/// <summary>
/// The states of a signature, as the wire carries them.
/// </summary>
public static class SignatureStatuses
{
    /// <summary>The state of a signature that waits for its verification.</summary>
    public const string Pending = "pending";

    /// <summary>The state of a signature that holds.</summary>
    public const string Valid = "valid";

    /// <summary>The state of a signature that does not hold.</summary>
    public const string Invalid = "invalid";

    /// <summary>The state of a signature whose certificate was taken back.</summary>
    public const string Revoked = "revoked";

    /// <summary>
    /// The vocabulary of the states: one row per state, with the word the contract
    /// carries.
    /// </summary>
    private static readonly (SignatureStatus Status, string Wire)[] TheVocabulary =
    [
        (SignatureStatus.Pending, Pending),
        (SignatureStatus.Valid, Valid),
        (SignatureStatus.Invalid, Invalid),
        (SignatureStatus.Revoked, Revoked),
    ];

    /// <summary>
    /// The name of the state, as the contract carries it.
    /// </summary>
    /// <param name="status">The state of the signature.</param>
    /// <returns>The name of the state on the wire.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The state is not one of the four of the vocabulary.
    /// </exception>
    public static string ToWire(this SignatureStatus status)
    {
        foreach (var row in TheVocabulary)
        {
            if (row.Status == status)
            {
                return row.Wire;
            }
        }

        throw new ArgumentOutOfRangeException(
            nameof(status),
            status,
            "The state of a signature is not known.");
    }

    /// <summary>
    /// Reads a state from the wire.
    /// </summary>
    /// <remarks>
    /// A state that is not one of the four is a broken answer: it is not read as the
    /// state of a signature that waits, because a record that says how a signature stands
    /// and does not know is a record that lies.
    /// </remarks>
    /// <param name="value">The state on the wire.</param>
    /// <param name="status">The state that was read.</param>
    /// <returns>Whether the state was one of the four.</returns>
    public static bool TryParse(string? value, out SignatureStatus status)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Pending:
                status = SignatureStatus.Pending;
                return true;
            case Valid:
                status = SignatureStatus.Valid;
                return true;
            case Invalid:
                status = SignatureStatus.Invalid;
                return true;
            case Revoked:
                status = SignatureStatus.Revoked;
                return true;
            default:
                status = SignatureStatus.Unknown;
                return false;
        }
    }
}
