using WorkflowManager.Core.Directory;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Writes the projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The projection is written by the platform itself and by nobody else: a row is written
/// when the platform refreshes what the identity provider told it about a person. A
/// caller of the API never writes into it, so a person of the directory cannot be
/// changed from the outside.
/// </remarks>
public interface IDirectoryWriter
{
    /// <summary>
    /// Writes what the identity provider told about a person. The row of the person is
    /// replaced by what is written here.
    /// </summary>
    Task RefreshUserAsync(DirectoryUser user, CancellationToken cancellationToken);

    /// <summary>
    /// Writes what the identity provider told about an organisational unit. The row of
    /// the unit is replaced by what is written here.
    /// </summary>
    Task RefreshOrgUnitAsync(DirectoryOrgUnit orgUnit, CancellationToken cancellationToken);
}
