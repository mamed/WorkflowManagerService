namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// The rules of the templates of the documents that are the same for every deployment:
/// how long a name may be, how long a checkout lasts, and how many placeholders a
/// version may carry.
/// </summary>
/// <remarks>
/// The lengths are the lengths of the contract of the web client (D17): a body that
/// carries a longer name is refused at the boundary of the CMS and never reaches the
/// platform.
/// </remarks>
public static class DocumentTemplatePolicy
{
    /// <summary>The longest code a template may carry, in characters.</summary>
    public const int CodeMaxLength = 64;

    /// <summary>The longest name a template may carry, in characters.</summary>
    public const int NameMaxLength = 200;

    /// <summary>The longest key of the object of a version, in characters.</summary>
    public const int StorageKeyMaxLength = 512;

    /// <summary>The longest hash of the content of a version, in characters.</summary>
    public const int ContentSha256MaxLength = 64;

    /// <summary>The longest name of a placeholder, in characters.</summary>
    public const int PlaceholderNameMaxLength = 128;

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
    /// The most characters of the key of the object of a rendered document.
    /// </summary>
    public const int RenderedStorageKeyMaxLength = 512;

    /// <summary>
    /// The most characters of the hash of the bytes of a rendered document.
    /// </summary>
    public const int RenderedSha256MaxLength = 64;
}
