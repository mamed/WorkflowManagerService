namespace WorkflowManager.Core.Signatures;

/// <summary>
/// The method of a signature (D18, D24).
/// </summary>
/// <remarks>
/// The method is the choice of the caller: the Argon2id PIN of the CMS (D24) or the
/// certificate of the PKI (D18). The record of the signature says which of the two it
/// was, and the platform holds no opinion about it: the signature itself is the work of
/// the backend-for-frontend (D51, D55), and the platform stores the record of it.
/// </remarks>
public enum SignatureMethod
{
    /// <summary>
    /// The method is not one of the two: a broken answer, and not the method of a
    /// signature.
    /// </summary>
    Unknown = 0,

    /// <summary>The signature was made with the PIN of the caller.</summary>
    Pin,

    /// <summary>The signature was made with a certificate of the PKI.</summary>
    PkiX509,
}

/// <summary>
/// The methods of a signature, as the wire carries them.
/// </summary>
public static class SignatureMethods
{
    /// <summary>The method of a signature made with the PIN of the caller.</summary>
    public const string Pin = "pin";

    /// <summary>The method of a signature made with a certificate of the PKI.</summary>
    public const string PkiX509 = "pki_x509";

    /// <summary>
    /// The vocabulary of the methods: one row per method, with the word the contract
    /// carries.
    /// </summary>
    private static readonly (SignatureMethod Method, string Wire)[] TheVocabulary =
    [
        (SignatureMethod.Pin, Pin),
        (SignatureMethod.PkiX509, PkiX509),
    ];

    /// <summary>
    /// The name of the method, as the contract carries it.
    /// </summary>
    /// <param name="method">The method of the signature.</param>
    /// <returns>The name of the method on the wire.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The method is not one of the two of the vocabulary.
    /// </exception>
    public static string ToWire(this SignatureMethod method)
    {
        foreach (var row in TheVocabulary)
        {
            if (row.Method == method)
            {
                return row.Wire;
            }
        }

        throw new ArgumentOutOfRangeException(
            nameof(method),
            method,
            "The method of a signature is not known.");
    }

    /// <summary>
    /// Reads a method from the wire.
    /// </summary>
    /// <remarks>
    /// A method that is not one of the two is a broken answer: it is not read as the
    /// method of a signature, because a record that says how a document was signed and
    /// does not know how is a record that lies.
    /// </remarks>
    /// <param name="value">The method on the wire.</param>
    /// <param name="method">The method that was read.</param>
    /// <returns>Whether the method was one of the two.</returns>
    public static bool TryParse(string? value, out SignatureMethod method)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Pin:
                method = SignatureMethod.Pin;
                return true;
            case PkiX509:
                method = SignatureMethod.PkiX509;
                return true;
            default:
                method = SignatureMethod.Unknown;
                return false;
        }
    }
}
