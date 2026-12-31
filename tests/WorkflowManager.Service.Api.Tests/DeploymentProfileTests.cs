using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Service.Api.Hosting;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The shape of the deployment: the platform of the Correspondence Management System has
/// no AI Manager of its own, no dashboard of the scheduler and no right to create
/// anything.
/// </summary>
public class DeploymentProfileTests
{
    private const string ConnectionString = "Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only";

    [Fact]
    public void A_deployment_that_names_an_unknown_profile_refuses_to_start()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Deployment:Profile", "the-profile-of-nobody"));

        var failure = Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development)));

        Assert.Contains("Deployment:Profile", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_deployment_of_the_cms_that_names_the_ai_manager_refuses_to_start()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Deployment:Profile", "cms"),
            ("AiManager:BaseAddress", "http://ai-manager:5100"));

        var failure = Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development)));

        Assert.Contains("AiManager:BaseAddress", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_deployment_of_the_cms_that_brings_the_schema_up_refuses_to_start()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Deployment:Profile", "cms"),
            ("Database:ApplyMigrations", "true"));

        var failure = Assert.Throws<InvalidOperationException>(() =>
            services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development)));

        Assert.Contains("Database:ApplyMigrations", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_deployment_of_the_cms_has_no_client_of_the_ai_manager()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Authentication:Authority", "https://identity.example.test"),
            ("Deployment:Profile", "cms"));

        services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development));

        using var provider = services.BuildServiceProvider();

        Assert.Null(provider.GetService<IAiManagerClient>());
    }

    [Fact]
    public void The_platform_has_a_client_of_the_ai_manager()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(
            ("ConnectionStrings:WorkflowManager", ConnectionString),
            ("Authentication:Authority", "https://identity.example.test"),
            ("AiManager:BaseAddress", "http://ai-manager:5100"));

        services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Development));

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<IAiManagerClient>());
    }

    [Fact]
    public async Task A_deployment_of_the_cms_has_no_dashboard_of_the_scheduler()
    {
        using var factory = new ApiFactory
        {
            DeploymentProfile = "cms",
            RegistersFakeAiManager = false,
        };

        using var client = factory.CreateClient();

        var response = await client.GetAsync("/hangfire");

        // The dashboard is not a route of the deployment of the CMS, and the matrix of the
        // caller classes refuses it for every caller: the posture of default-deny answers
        // with a 403, and it does not tell whether the route exists.
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_deployment_of_the_cms_has_no_invocations_of_the_ai_manager()
    {
        using var factory = new ApiFactory
        {
            DeploymentProfile = "cms",
            RegistersFakeAiManager = false,
        };

        using var client = factory.CreateAuthenticatedClient();

        var response = await client.GetAsync("/api/v1/ai-invocations");

        // The invocations of the AI Manager are not a route of the deployment of the CMS,
        // and the route is not in the matrix of the caller classes: the posture of
        // default-deny answers with a 403, and it does not tell whether the route exists.
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task The_platform_has_a_dashboard_of_the_scheduler()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/hangfire");

        // The dashboard is not for everybody: a caller without the privilege is refused.
        // A route that is not there answers "not found" instead.
        Assert.NotEqual(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void A_run_that_brings_the_schema_up_needs_no_identity_provider()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(("ConnectionStrings:WorkflowManager", ConnectionString));

        // The run serves no request, so it needs no identity provider: a deployment that
        // brings its schema up does not have to name one to do it.
        services.AddWorkflowManagerApi(configuration, new TestHostEnvironment(Environments.Production), migrateOnly: true);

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
