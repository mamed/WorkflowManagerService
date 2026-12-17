using System.Reflection;
using NetArchTest.Rules;

namespace WorkflowManager.ArchTests;

/// <summary>
/// Enforces the Clean Architecture boundary described in
/// docs/workflow_manager_service_technical_specification.md (section 3) and the
/// phase plan (Phase 0). Every rule here is a leak that would let workflow
/// engine, ORM, or host concerns reach into the domain layer.
/// </summary>
public class ArchitectureTests
{
    private const string CoreAssembly = "WorkflowManager.Core";
    private const string ApplicationAssembly = "WorkflowManager.Application";
    private const string InfrastructureAssembly = "WorkflowManager.Infrastructure";
    private const string ApiAssembly = "WorkflowManager.Service.Api";
    private const string UiAssembly = "WorkflowManager.UI.Web";
    private const string ContractsAssembly = "WorkflowManager.Client.Contracts";

    private static readonly string[] FrameworkAndEngineAssemblies =
    [
        "Elsa",
        "Hangfire",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Serilog",
        "Microsoft.AspNetCore",
    ];

    [Fact]
    public void Core_must_not_depend_on_outer_layers_or_frameworks()
    {
        var core = LoadAssembly(CoreAssembly);

        Types.InAssembly(core).Should().NotHaveDependencyOnAny(
            ApplicationAssembly,
            InfrastructureAssembly,
            ApiAssembly,
            UiAssembly,
            ContractsAssembly);

        foreach (var forbidden in FrameworkAndEngineAssemblies)
        {
            Types.InAssembly(core).Should().NotHaveDependencyOn(forbidden);
        }

        AssertNoAssemblyReference(core, ApplicationAssembly, InfrastructureAssembly, ApiAssembly, UiAssembly, ContractsAssembly);
        AssertNoAssemblyReference(core, "Elsa.", "Hangfire.", "Microsoft.EntityFrameworkCore", "Npgsql.", "Serilog.");
    }

    [Fact]
    public void Application_must_not_depend_on_outer_layers_or_frameworks()
    {
        var application = LoadAssembly(ApplicationAssembly);

        Types.InAssembly(application).Should().NotHaveDependencyOnAny(
            InfrastructureAssembly,
            ApiAssembly,
            UiAssembly);

        foreach (var forbidden in FrameworkAndEngineAssemblies)
        {
            Types.InAssembly(application).Should().NotHaveDependencyOn(forbidden);
        }

        AssertNoAssemblyReference(application, InfrastructureAssembly, ApiAssembly, UiAssembly);
        AssertNoAssemblyReference(application, "Elsa.", "Hangfire.", "Microsoft.EntityFrameworkCore", "Npgsql.", "Serilog.");
    }

    [Fact]
    public void Client_contracts_must_not_leak_engine_or_orm_types()
    {
        var contracts = LoadAssembly(ContractsAssembly);

        Types.InAssembly(contracts).Should().NotHaveDependencyOnAny("Elsa", "Hangfire", "Microsoft.EntityFrameworkCore", "Npgsql.");

        AssertNoAssemblyReference(contracts, "Elsa.", "Hangfire.", "Microsoft.EntityFrameworkCore", "Npgsql.");
    }

    [Fact]
    public void Client_contracts_must_not_reference_internal_layers()
    {
        var contracts = LoadAssembly(ContractsAssembly);

        AssertNoAssemblyReference(contracts, CoreAssembly, ApplicationAssembly, InfrastructureAssembly, ApiAssembly, UiAssembly);
    }

    [Fact]
    public void Ui_web_must_not_talk_to_infrastructure_directly()
    {
        var ui = LoadAssembly(UiAssembly);

        AssertNoAssemblyReference(ui, InfrastructureAssembly);
    }

    [Fact]
    public void Domain_layer_assemblies_must_not_reference_each_other_outside_inward_directions()
    {
        // Application -> Core is allowed; Core -> Application is not.
        AssertNoAssemblyReference(LoadAssembly(CoreAssembly), ApplicationAssembly);

        // Infrastructure -> Application -> Core is allowed; the reverse is not.
        AssertNoAssemblyReference(LoadAssembly(ApplicationAssembly), InfrastructureAssembly);
        AssertNoAssemblyReference(LoadAssembly(InfrastructureAssembly), ApiAssembly, UiAssembly);
    }

    private static Assembly LoadAssembly(string name)
    {
        var assembly = Assembly.Load(new AssemblyName(name));
        Assert.NotNull(assembly);
        return assembly;
    }

    /// <summary>
    /// Type-level rules (NetArchTest) cannot see an assembly that is referenced but
    /// never used from a type. This asserts on the raw metadata references so a
    /// leaked reference fails even when no type consumes it yet.
    /// </summary>
    private static void AssertNoAssemblyReference(Assembly assembly, params string[] forbiddenPrefixes)
    {
        var offending = assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => forbiddenPrefixes.Any(prefix =>
                name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            offending.Length == 0,
            $"{assembly.GetName().Name} must not reference: {string.Join(", ", offending)}");
    }
}
