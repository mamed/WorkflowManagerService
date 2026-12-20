using System.Net;
using System.Threading.RateLimiting;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Exporter;
using WorkflowManager.Application;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Infrastructure;
using WorkflowManager.Infrastructure.Engines.Elsa;
using WorkflowManager.Infrastructure.Engines.Hangfire;
using WorkflowManager.Infrastructure.Integrations;
using WorkflowManager.Infrastructure.Observability;
using WorkflowManager.Service.Api.Health;
using WorkflowManager.Service.Api.Hubs;
using WorkflowManager.Service.Api.Publishing;

namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// Registers everything the host needs.
/// </summary>
public static class ApiServiceCollectionExtensions
{
    /// <summary>
    /// The policy that guards the administration endpoints of a tenant.
    /// </summary>
    public const string AdministratorPolicy = "WorkflowAdministrator";

    /// <summary>
    /// The claim that carries the roles of the caller.
    /// </summary>
    public const string RoleClaimType = "role";

    public static IServiceCollection AddWorkflowManagerApi(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var connectionString = configuration.GetConnectionString("WorkflowManager")
            ?? throw new InvalidOperationException(
                "The connection string 'WorkflowManager' is not configured.");

        // The trail of the platform may live in a database of its own: the sink, the store
        // of the logs and the job that brings their table up all talk to that database.
        // A deployment that does not name one keeps the logs next to the data of the
        // platform - an empty name is no name.
        var logConnectionString = DiagnosticLogConnection
            .Resolve(connectionString, configuration.GetConnectionString("WorkflowManagerLogs"))
            .ConnectionString;

        // The rate limit is read once, when the host starts, and not per request: a limit
        // that is not a number of permits is a mistake of the deployment, and the host
        // says so at once instead of throwing at the first request that is limited.
        var permitLimit = configuration.GetValue("RateLimiting:PermitLimit", 120);

        if (permitLimit <= 0)
        {
            throw new InvalidOperationException(
                "The rate limit of the platform must be a number of permits above zero. " +
                "Set 'RateLimiting:PermitLimit' to a positive number.");
        }

        var authority = configuration["Authentication:Authority"];
        var audience = configuration["Authentication:Audience"];
        var signingKey = configuration["Authentication:SigningKey"];

        // The authentication of a deployment is the identity provider. A symmetric key is
        // a development convenience, and a deployment that carries one would accept every
        // token signed with it: the host refuses to start instead.
        if (!string.IsNullOrWhiteSpace(signingKey) && !environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "The symmetric signing key is only for development. A deployment authenticates through the authority of its identity provider.");
        }

        if (string.IsNullOrWhiteSpace(authority) && string.IsNullOrWhiteSpace(signingKey))
        {
            throw new InvalidOperationException(
                "The authentication of the platform is not configured: set 'Authentication:Authority'.");
        }

        // The host owns the scheduler's storage, so the dashboard, the worker and the
        // adapter all use the same one. The workers ask the storage for work every few
        // seconds: how often is a decision of the deployment.
        var storageOptions = new PostgreSqlStorageOptions
        {
            PrepareSchemaIfNecessary = true,
            QueuePollInterval = configuration.GetValue("Jobs:QueuePollInterval", TimeSpan.FromSeconds(15)),
        };

        var storage = new PostgreSqlStorage(
            new NpgsqlConnectionFactory(connectionString, storageOptions),
            storageOptions);

        services.AddWorkflowManagerApplication();
        services.AddWorkflowManagerInfrastructure(
            connectionString,
            ReadAiManagerOptions(configuration),
            logConnectionString);

        // The engine host: Elsa's own services, with its own schema and tables.
        services.AddWorkflowManagerEngine(connectionString);
        services.AddWorkflowManagerScheduler(storage);
        services.AddWorkflowManagerObservability(
            configuration["ServiceName"] ?? "WorkflowManager",
            logConnectionString,
            ReadObservabilityOptions(configuration));

        services.AddScoped<CorrelationContext>();
        services.AddScoped<IActorContext, ActorContext>();

        // The headers of the proxy are only read for the proxies the deployment names: a
        // header that anybody may send would tell the platform that the caller speaks
        // TLS, and the redirect to HTTPS would follow it.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            foreach (var proxy in configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
            {
                if (IPAddress.TryParse(proxy, out var address))
                {
                    options.KnownProxies.Add(address);
                }
            }
        });

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = authority;
                options.Audience = audience;
                options.RequireHttpsMetadata = configuration.GetValue("Authentication:RequireHttpsMetadata", true);

                // A browser cannot carry a header on a WebSocket, so the token of the
                // client arrives in the query of the handshake. It is only read for the
                // hub: every other request carries the token in its header.
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];

                        if (!string.IsNullOrWhiteSpace(accessToken) &&
                            context.HttpContext.Request.Path.StartsWithSegments(WorkflowHubContract.Path))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    },
                };

                if (!string.IsNullOrWhiteSpace(signingKey))
                {
                    // A symmetric key is only for local development and for the tests; a
                    // deployment uses the authority of the identity provider.
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = !string.IsNullOrWhiteSpace(options.Authority),
                        ValidateAudience = !string.IsNullOrWhiteSpace(options.Audience),
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(signingKey)),
                        ValidateLifetime = true,
                    };
                }
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(AdministratorPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => HasAdministratorRole(context.User)));

            // The dashboard of the scheduler shows the jobs of every tenant, so it is
            // guarded by a privilege of the platform and not by the role of a tenant.
            options.AddPolicy(PlatformOperatorPolicy.Name, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => PlatformOperatorPolicy.IsSatisfiedBy(context.User)));
        });

        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // The limit belongs to a tenant, not to the platform: a tenant that asks a lot
            // may not take the room of the others. The caller that carries no tenant is
            // counted by its address.
            options.AddPolicy("api", httpContext =>
            {
                var tenant = ActorClaims.TenantOf(httpContext.User);

                var partition = string.IsNullOrWhiteSpace(tenant)
                    ? $"address:{httpContext.Connection.RemoteIpAddress}"
                    : $"tenant:{tenant}";

                return RateLimitPartition.GetFixedWindowLimiter(
                    partition,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permitLimit,
                        Window = TimeSpan.FromSeconds(60),
                        QueueLimit = 0,
                    });
            });
        });

        // The dashboard and the background worker use the storage the infrastructure
        // registered, so the scheduler has exactly one.
        services.AddHangfire(configuration => configuration.UseStorage(storage));

        // The jobs of the platform run in a scope of their own: the activator of the
        // platform is named here, so the workers do not depend on the static one that
        // Hangfire falls back to.
        services.AddHangfireServer((provider, options) =>
        {
            options.WorkerCount = configuration.GetValue("Jobs:WorkerCount", 4);
            options.Activator = provider.GetRequiredService<JobActivator>();

            // The scheduler of the host moves the jobs whose time has come into the queue.
            options.SchedulePollingInterval = configuration.GetValue(
                "Jobs:SchedulePollingInterval",
                TimeSpan.FromSeconds(15));
        });

        services.AddSignalR();
        services.AddHealthChecks().AddCheck<PostgresHealthCheck>("postgres", tags: ["ready"]);

        services.AddScoped<IOutboxPublisher, HubOutboxPublisher>();

        // The recurring jobs of the platform are scheduled in the background: the storage
        // of the scheduler may not be ready when the host starts, and a job that cannot
        // be scheduled must not keep the service from serving the requests it can serve.
        services.AddSingleton<IRetryPause, TaskRetryPause>();
        services.AddHostedService<PlatformJobsRegistrationHostedService>();

        return services;
    }

    /// <summary>
    /// Whether the caller holds the administrator role of a tenant.
    /// </summary>
    private static bool HasAdministratorRole(System.Security.Claims.ClaimsPrincipal user) =>
        TokenClaims.HasRole(user, Roles.Administrator)
        || TokenClaims.HasRole(user, "Administrator")
        || TokenClaims.HasScope(user, "workflow.admin");

    /// <summary>
    /// The collector the traces and the metrics go to.
    /// </summary>
    /// <summary>
    /// How the platform talks to the AI Manager: the address, the time it may take and
    /// the key it is called with come from the configuration of the deployment.
    /// </summary>
    private static AiManagerOptions ReadAiManagerOptions(IConfiguration configuration) =>
        new()
        {
            BaseAddress = configuration["AiManager:BaseAddress"] ?? "http://localhost:5100",
            TimeoutSeconds = configuration.GetValue("AiManager:TimeoutSeconds", 30),
            ApiKey = configuration["AiManager:ApiKey"],
            BearerToken = configuration["AiManager:BearerToken"],
        };

    private static ObservabilityOptions ReadObservabilityOptions(IConfiguration configuration)
    {
        var protocol = OtlpExportProtocol.Grpc;

        if (Enum.TryParse<OtlpExportProtocol>(configuration["Observability:OtlpProtocol"], ignoreCase: true, out var parsed))
        {
            protocol = parsed;
        }

        return new ObservabilityOptions
        {
            OtlpEndpoint = configuration["Observability:OtlpEndpoint"],
            OtlpProtocol = protocol,
        };
    }

}
