using System.Reflection;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.ArchTests;

/// <summary>
/// A request of the application layer that does not declare a permission is run without
/// any check at all — the authorization behavior skips it. That is how publishing a
/// workflow definition was open to every authenticated user. These tests keep the
/// requests honest.
/// </summary>
public class AuthorizationTests
{
    /// <summary>
    /// The requests that ask for no permission, and why that is right. Every other request
    /// of the application layer has to declare one.
    /// </summary>
    private static readonly Dictionary<string, string> RequestsWithoutAPermission = new(StringComparer.Ordinal)
    {
        ["SyncUserIdentityRequest"] =
            "It writes the identity of the caller, and the endpoint fills every field of it from the token.",
    };

    [Fact]
    public void Every_request_of_the_application_layer_declares_a_permission()
    {
        var assembly = typeof(IRequestDispatcher).Assembly;

        var requests = assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract)
            .Where(type => type.GetInterfaces().Any(contract =>
                contract.IsGenericType &&
                contract.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .ToArray();

        Assert.NotEmpty(requests);

        var unguarded = requests
            .Where(type => !typeof(IAuthorizableRequest).IsAssignableFrom(type))
            .Where(type => !RequestsWithoutAPermission.ContainsKey(type.Name))
            .Select(type => type.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            unguarded.Length == 0,
            $"These requests run without a permission: {string.Join(", ", unguarded)}. " +
            "A request that touches a resource has to implement IAuthorizableRequest, " +
            "or be listed in RequestsWithoutAPermission with the reason why.");
    }

    [Fact]
    public void Every_permission_a_request_asks_for_is_registered()
    {
        var assembly = typeof(IRequestDispatcher).Assembly;

        var registry = new Application.Security.PermissionRegistry([]);

        var unknown = assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract)
            .Where(type => typeof(IAuthorizableRequest).IsAssignableFrom(type))
            .Select(type => (Type: type, Permission: type.GetProperty(nameof(IAuthorizableRequest.RequiredPermission))!))
            .Where(entry => entry.Permission is not null)
            .Select(entry => (entry.Type.Name, Key: entry.Permission.GetValue(Activator.CreateInstance(entry.Type)!) as string))
            .Where(entry => entry.Key is not null)
            .Where(entry => !registry.IsKnown(Core.Security.PermissionKey.Create(entry.Key!)))
            .Select(entry => $"{entry.Name} asks for '{entry.Key}'")
            .OrderBy(text => text, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            unknown.Length == 0,
            $"These requests ask for a permission that is not registered: {string.Join(", ", unknown)}.");
    }

    /// <summary>
    /// The permission keys are defined twice - once in the domain and once in the contract of
    /// the clients - because the contract may not reference the domain. A client stores the
    /// value of the contract in its access control entries and the platform compares those
    /// entries with the value of the domain, so the two catalogues have to hold the same
    /// permissions. A key that was added to one of them and not to the other would deny
    /// every entry the client had written.
    /// </summary>
    [Fact]
    public void The_catalogue_of_the_domain_and_the_catalogue_of_the_contract_agree()
    {
        var domain = Core.Security.PermissionKey.All
            .Select(key => key.Value)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        var contract = Client.Contracts.Security.PermissionKeys.All
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(domain, contract);
    }

    /// <summary>
    /// The names of the roles are defined twice — once in the domain and once in the
    /// contract of the clients — for the same reason the permission keys are: the contract
    /// may not reference the domain. A role that was renamed in one of them and not in the
    /// other would open the wrong door.
    /// </summary>
    [Fact]
    public void The_names_of_the_roles_of_the_domain_and_of_the_contract_agree()
    {
        var domain = Core.Security.RoleName.Names.OrderBy(name => name, StringComparer.Ordinal);

        var contract = new[]
        {
            Client.Contracts.Security.Roles.Administrator,
            Client.Contracts.Security.Roles.PlatformOperator,
            Client.Contracts.Security.Roles.BaselineAdministrator,
            Client.Contracts.Security.Roles.BaselinePlatformOperator,
        }.OrderBy(name => name, StringComparer.Ordinal);

        Assert.Equal(domain, contract);
    }

    /// <summary>
    /// The scopes that open the doors of the administration are scopes and not roles:
    /// they live in a class of their own, in the domain and in the contract, and a
    /// tenant may not grant one of them as a role.
    /// </summary>
    [Fact]
    public void The_names_of_the_scopes_of_the_domain_and_of_the_contract_agree()
    {
        var domain = Core.Security.AdminScope.All.OrderBy(scope => scope, StringComparer.Ordinal);

        var contract = new[]
        {
            Client.Contracts.Security.AdminScopes.Administration,
            Client.Contracts.Security.AdminScopes.Deployment,
        }.OrderBy(scope => scope, StringComparer.Ordinal);

        Assert.Equal(domain, contract);
    }

    /// <summary>
    /// The names of the roles live in one place — the domain — and the host of the API
    /// asks the domain for them: a name that is written in the host and in the domain
    /// drifts, and the door that the name opens is then the wrong one.
    /// </summary>
    [Fact]
    public void The_host_of_the_administration_asks_the_domain_for_the_names_of_the_roles()
    {
        var domain = Core.Security.RoleName.Names
            .Concat(Core.Security.AdminScope.All)
            .OrderBy(name => name, StringComparer.Ordinal);

        // The host keeps the roles and the scopes apart: a scope is not a role, and it
        // is checked for what it is.
        var host = Service.Api.Hosting.AdminPortalPolicy.RoleNames
            .Concat(Service.Api.Hosting.AdminPortalPolicy.ScopeNames)
            .OrderBy(name => name, StringComparer.Ordinal);

        Assert.Equal(domain, host);
    }
}
