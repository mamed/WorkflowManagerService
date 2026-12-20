using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using WorkflowManager.Service.Api.Hosting;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The authentication of the host: a deployment authenticates through its identity
/// provider, and a symmetric key is a convenience of development only.
/// </summary>
public class AuthenticationConfigurationTests
{
    private const string ConnectionString = "Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only";

    [Fact]
    public void A_deployment_that_carries_a_symmetric_signing_key_refuses_to_start()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Authentication:SigningKey", "a-symmetric-key-that-is-long-enough"));

        Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Production)));
    }

    [Fact]
    public void A_deployment_without_an_identity_provider_refuses_to_start()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(("ConnectionStrings:WorkflowManager", ConnectionString));

        Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Production)));
    }

    [Fact]
    public void A_deployment_with_an_identity_provider_starts()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Authentication:Authority", "https://identity.example.test"),
            ("Authentication:Audience", "workflow-manager"));

        services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Production));

        Assert.NotEmpty(services);
    }

    [Fact]
    public void Development_may_use_a_symmetric_signing_key()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Authentication:SigningKey", "a-symmetric-key-that-is-long-enough"));

        services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development));

        Assert.NotEmpty(services);
    }

    /// <summary>
    /// The rate limit is a number of permits. A limit that is not one is a mistake of the
    /// deployment, and the host says so when it starts and not at the first request that
    /// is limited.
    /// </summary>
    [Fact]
    public void A_rate_limit_of_no_permits_refuses_to_start()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("RateLimiting:PermitLimit", "0"));

        var failure = Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development)));

        Assert.Contains("RateLimiting:PermitLimit", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_negative_rate_limit_refuses_to_start()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("RateLimiting:PermitLimit", "-1"));

        Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development)));
    }

    [Fact]
    public void A_rate_limit_of_permits_starts()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Authentication:SigningKey", "a-symmetric-key-that-is-long-enough"),
            ("RateLimiting:PermitLimit", "60"));

        services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development));

        Assert.NotEmpty(services);
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(
                setting => setting.Key,
                setting => setting.Value))
            .Build();

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "WorkflowManager.Service.Api.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
