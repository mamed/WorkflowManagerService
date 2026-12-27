using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// The rules of the templates of the documents that are the same for every deployment:
/// how long a name may be, how long a checkout lasts, how many placeholders a
/// version may carry, and which levels of a template a caller may see.
/// </summary>
/// <remarks>
/// The lengths are the lengths of the contract of the web client (D17): a body that
/// carries a longer name is refused at the boundary of the CMS and never reaches the
/// platform.
/// <para>
/// The rule of the levels lives here and in no other place: the list of the studio and
/// the read of one template ask the same question, and a copy of a rule drifts.
/// </para>
/// </remarks>
public static class DocumentTemplatePolicy
{
    /// <summary>The longest code a template may carry, in characters.</summary>
    public const int CodeMaxLength = 64;

    /// <summary>The longest name a template may carry, in characters.</summary>
    public const int NameMaxLength = 200;

    /// <summary>
    /// The longest key of a clean object may carry, in characters.
    /// </summary>
    /// <remarks>
    /// The key of the file of a version and the key of a rendered document are keys of
    /// clean objects, and they live under the same prefixes: one length is enough for
    /// the two of them.
    /// </remarks>
    public const int StorageKeyMaxLength = 512;

    /// <summary>
    /// The longest hash of the bytes of a file may be, in characters.
    /// </summary>
    /// <remarks>
    /// The hash of the content of a version and the hash of the bytes of a rendered
    /// document are hashes of the same thing: one length is enough for the two of them.
    /// </remarks>
    public const int Sha256MaxLength = 64;

    /// <summary>The longest name of a placeholder, in characters.</summary>
    public const int PlaceholderNameMaxLength = 128;

    /// <summary>
    /// The longest reason of a refusal, in characters.
    /// </summary>
    /// <remarks>
    /// The reason of a refusal is the reason of the officer and it stays with the
    /// version, so it is bounded: the bound is the length of the column that carries it,
    /// and a reason that is longer than the column is a payload that cannot be written.
    /// </remarks>
    public const int RefusalReasonMaxLength = 256;

    /// <summary>
    /// The most placeholders a version may carry.
    /// </summary>
    /// <remarks>
    /// The contract does not name a limit, and a version that carries a thousand
    /// placeholders is a document that no officer will read: the limit is the house's
    /// and it is here, where the rule is.
    /// </remarks>
    public const int MaxPlaceholders = 256;

    /// <summary>
    /// How long the lock of a document that is rendered lasts, in minutes.
    /// </summary>
    /// <remarks>
    /// The lock is the lock of the document (A-18): the platform holds it, so that two
    /// officers do not render the same document at the same moment. The lock is short,
    /// because a lock that outlives the pod that holds it is a lock that nobody may
    /// open — a quarter of an hour is the longest a lease of the CMS lasts (D-29), and
    /// the lock follows the same rule.
    /// </remarks>
    public const int DocumentLockMinutes = 15;

    /// <summary>
    /// The most characters of the id of the document that is rendered.
    /// </summary>
    /// <remarks>
    /// The id of a document is the id of the correspondence version it is rendered from,
    /// and the contract of the web client bounds it (D17).
    /// </remarks>
    public const int DocumentIdMaxLength = 64;

    /// <summary>
    /// The levels a template may carry (§4.5).
    /// </summary>
    /// <remarks>
    /// The default level is visible to every caller of the tenant, and the other two
    /// need the clearance. The clearance is a right of the caller and not of the
    /// template, so it is asked once for the tenant.
    /// </remarks>
    public static IReadOnlyList<CorrespondenceClassification> AllLevels =>
    [
        CorrespondenceClassification.Normal,
        CorrespondenceClassification.Secret,
        CorrespondenceClassification.Restricted,
    ];

    /// <summary>
    /// The levels of the templates a caller may see, given the clearance it holds.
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
    /// Whether a template of that level is visible to a caller.
    /// </summary>
    /// <param name="classification">The level of the template.</param>
    /// <param name="cleared">
    /// Whether the caller holds the clearance over the levels that are not the default
    /// one.
    /// </param>
    public static bool IsVisible(CorrespondenceClassification classification, bool cleared) =>
        cleared || classification == CorrespondenceClassification.Normal;
}
