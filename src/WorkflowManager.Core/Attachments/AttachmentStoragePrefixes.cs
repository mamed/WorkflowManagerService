using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Attachments;

/// <summary>
/// The prefixes the clean objects of the attachments live under.
/// </summary>
/// <remarks>
/// The rule of D4: a clean object is written under the prefix of the level of its
/// attachment, so an object may never be read under a prefix that lets a caller see it
/// who may not see the item it belongs to.
/// <para>
/// The rule lives here and in no other place of the platform. The backend-for-frontend
/// writes the object and carries its own copy of the rule - the two services share no
/// runtime library - and the platform checks the key it is given against the rule, so a
/// key that was written under the wrong prefix is refused instead of being served.
/// </para>
/// </remarks>
public static class AttachmentStoragePrefixes
{
    /// <summary>The root of the clean objects.</summary>
    public const string Root = "av-clean/";

    /// <summary>The prefix of the clean objects of the default level.</summary>
    public const string Normal = "av-clean/normal/";

    /// <summary>The prefix of the clean objects of the level only a cleared caller may see.</summary>
    public const string Secret = "av-clean/secret/";

    /// <summary>The prefix of the clean objects of the level no listing returns.</summary>
    public const string Restricted = "av-clean/restricted/";

    /// <summary>
    /// The prefix of the clean objects of the given level.
    /// </summary>
    public static string For(CorrespondenceClassification classification) =>
        classification switch
        {
            CorrespondenceClassification.Normal => Normal,
            CorrespondenceClassification.Secret => Secret,
            CorrespondenceClassification.Restricted => Restricted,
            _ => throw new ArgumentOutOfRangeException(
                nameof(classification),
                classification,
                "The level of sensitivity is not known."),
        };

    /// <summary>
    /// Whether the key of an object lies under the prefix of the given level.
    /// </summary>
    public static bool Holds(string storageKey, CorrespondenceClassification classification) =>
        !string.IsNullOrWhiteSpace(storageKey) &&
        storageKey.StartsWith(For(classification), StringComparison.Ordinal);
}
