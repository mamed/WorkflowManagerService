using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Signatures;

/// <summary>
/// The rules of the records of the signatures that are the same for every deployment:
/// how long the fields of a record may be, how large the signature itself may be, and
/// which levels of a record a caller may see.
/// </summary>
/// <remarks>
/// The lengths are the lengths of the contract of the web client (D18): a body that
/// carries a longer field is refused at the boundary of the CMS and never reaches the
/// platform.
/// <para>
/// The rule of the levels lives here and in no other place: the list of the signatures
/// of a document and the read of one record ask the same question, and a copy of a rule
/// drifts.
/// </para>
/// </remarks>
public static class SignaturePolicy
{
    /// <summary>The longest id of a document may be, in characters.</summary>
    /// <remarks>
    /// The id of a document is the id the CMS gives to the version of a correspondence
    /// that was rendered, and the contract of the web client bounds it.
    /// </remarks>
    public const int DocumentIdMaxLength = 64;

    /// <summary>The longest thumbprint of a certificate may be, in characters.</summary>
    public const int CertificateThumbprintMaxLength = 128;

    /// <summary>
    /// The longest token of a time-stamp may be, in characters.
    /// </summary>
    /// <remarks>
    /// The token of the time-stamp of RFC 3161 is carried by the record and it is
    /// bounded: the contract of the web client bounds it, and the column of the row
    /// follows the bound.
    /// </remarks>
    public const int TimestampTokenMaxLength = 4096;

    /// <summary>The longest hash of the bytes of a PDF may be, in characters.</summary>
    public const int RenderedPdfSha256MaxLength = 64;

    /// <summary>The longest identity of an officer may be, in characters.</summary>
    public const int IdentityMaxLength = 128;

    /// <summary>
    /// The most bytes the signature itself may be.
    /// </summary>
    /// <remarks>
    /// The record carries the bytes of the CMS detached (D55): the signature itself and
    /// the token of the time-stamp that was embedded in it. The cap is the house's, and
    /// it is generous enough for a detached CMS with a time-stamp in it — a few kilobytes
    /// — and small enough that a body may not fill the table.
    /// </remarks>
    public const int SignatureBytesMaxLength = 65536;

    /// <summary>
    /// The levels a record of a signature may carry (§4.5).
    /// </summary>
    /// <remarks>
    /// The default level is visible to every caller of the tenant, and the other two
    /// need the clearance. The clearance is a right of the caller and not of the record,
    /// so it is asked once for the tenant.
    /// </remarks>
    public static IReadOnlyList<CorrespondenceClassification> AllLevels =>
    [
        CorrespondenceClassification.Normal,
        CorrespondenceClassification.Secret,
        CorrespondenceClassification.Restricted,
    ];

    /// <summary>
    /// The levels of the records a caller may see, given the clearance it holds.
    /// </summary>
    /// <param name="cleared">
    /// Whether the caller holds the clearance over the levels that are not the default
    /// one.
    /// </param>
    public static IReadOnlyList<CorrespondenceClassification> LevelsVisibleTo(bool cleared) =>
        cleared
            ? AllLevels
            : [CorrespondenceClassification.Normal];

    /// <summary>
    /// Whether a record of that level is visible to a caller.
    /// </summary>
    /// <param name="classification">The level of the record.</param>
    /// <param name="cleared">
    /// Whether the caller holds the clearance over the levels that are not the default
    /// one.
    /// </param>
    public static bool IsVisible(CorrespondenceClassification classification, bool cleared) =>
        cleared || classification == CorrespondenceClassification.Normal;
}
