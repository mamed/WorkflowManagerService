namespace WorkflowManager.Core.Security;

/// <summary>
/// A user known to the platform. The record is synced from the identity provider;
/// <see cref="ExternalSubjectId"/> carries the provider's subject claim.
/// </summary>
public sealed class User
{
    private User()
    {
    }

    public string UserId { get; private set; } = string.Empty;

    public string ExternalSubjectId { get; private set; } = string.Empty;

    public string Username { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string TenantId { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    /// <summary>
    /// The version of the record. It grows with every change of the record, and it is
    /// the token a caller sends back in <c>If-Match</c>: a write that carries a version
    /// that is not the one of the row changes no row.
    /// </summary>
    public int Version { get; private set; } = RecordVersion.Initial;

    public static User Create(
        string userId,
        string externalSubjectId,
        string username,
        string email,
        string displayName,
        string tenantId,
        bool isActive = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        return new User
        {
            UserId = userId.Trim(),
            ExternalSubjectId = externalSubjectId?.Trim() ?? string.Empty,
            Username = username?.Trim() ?? string.Empty,
            Email = email?.Trim() ?? string.Empty,
            DisplayName = displayName?.Trim() ?? string.Empty,
            TenantId = tenantId.Trim(),
            IsActive = isActive,
            Version = RecordVersion.Initial,
        };
    }

    /// <summary>
    /// A user the administration creates: the record mints its own id.
    /// </summary>
    /// <remarks>
    /// The identity of a record is a decision of the domain and not of the layer that
    /// writes it: the layer that writes the record says what the record holds, and the
    /// domain says what it is called. The user the identity provider syncs carries the
    /// id the provider gave — that is <see cref="Create"/> — and the user the
    /// administration creates carries one the domain minted.
    /// </remarks>
    public static User CreateNew(
        string tenantId,
        string username,
        string email,
        string displayName,
        bool isActive = true) =>
        Create(
            Guid.NewGuid().ToString("D"),
            externalSubjectId: string.Empty,
            username,
            email,
            displayName,
            tenantId,
            isActive);

    /// <summary>
    /// The name a user of the administration is given: the name of the mail of the person
    /// when the administration gave one, and the name of the person otherwise.
    /// </summary>
    /// <remarks>
    /// A name that is the id of the record says nothing to a human: the administration
    /// shows the name of a person beside the things that person may do.
    /// </remarks>
    public static string DeriveUsername(string email, string displayName)
    {
        var fromMail = email?.Trim();

        if (!string.IsNullOrWhiteSpace(fromMail))
        {
            var at = fromMail.IndexOf('@', StringComparison.Ordinal);

            if (at > 0)
            {
                return fromMail[..at];
            }

            return fromMail;
        }

        return Slug(displayName);
    }

    /// <summary>
    /// The name of a person without the spaces and the marks that a name of a user may
    /// not carry.
    /// </summary>
    private static string Slug(string displayName)
    {
        var trimmed = displayName?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var slug = new string(trimmed
            .Where(character => char.IsLetterOrDigit(character) || character is '.' or '_' or '-')
            .Select(character => char.ToLowerInvariant(character))
            .ToArray());

        return slug;
    }

    /// <summary>
    /// Rebuilds a user from persisted state. A repository reads a row and restores the record
    /// instead of creating a new one.
    /// </summary>
    public static User Restore(
        string userId,
        string externalSubjectId,
        string username,
        string email,
        string displayName,
        string tenantId,
        bool isActive,
        int version) =>
        new()
        {
            UserId = userId,
            ExternalSubjectId = externalSubjectId,
            Username = username,
            Email = email,
            DisplayName = displayName,
            TenantId = tenantId,
            IsActive = isActive,
            Version = version,
        };
}
