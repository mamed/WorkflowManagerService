using Microsoft.Extensions.DependencyInjection;

namespace WorkflowManager.Client.Contracts;

/// <summary>
/// Registers the typed client. The bearer token is added by the caller, so the same
/// registration serves a user token and a service credential.
/// </summary>
public static class ClientContractsServiceCollectionExtensions
{
    public static IServiceCollection AddWorkflowManagerClient(
        this IServiceCollection services,
        Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        services.AddHttpClient<WorkflowManagerClient>(client => client.BaseAddress = baseAddress);

        return services;
    }
}
