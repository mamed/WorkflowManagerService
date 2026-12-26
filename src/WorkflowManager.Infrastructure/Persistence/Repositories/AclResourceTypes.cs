namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The resource types of the access control lists.
/// </summary>
/// <remarks>
/// The type of a list tells what the list covers: the list of the tenant covers every
/// resource of that tenant, and the list of a resource covers that resource alone. The
/// names live here, so the store of the lists and the store of the administration say
/// the same thing about the list of the tenant.
/// </remarks>
internal static class AclResourceTypes
{
    /// <summary>
    /// The resource type of the list that covers a whole tenant. Such a list belongs to
    /// the tenant itself, so it is matched on the tenant id and not on a resource id.
    /// </summary>
    public const string Tenant = "Tenant";
}
