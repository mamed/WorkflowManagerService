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
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Exporter;
using WorkflowManager.Application;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Infrastructure;
using WorkflowManager.Infrastructure.Engines.Elsa;
using WorkflowManager.Infrastructure.Engines.Hangfire;
using WorkflowManager.Infrastructure.Integrations;
using WorkflowManager.Infrastructure.Observability;
using WorkflowManager.Infrastructure.Persistence;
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
    /// The section of the configuration that names the AI Manager.
    /// </summary>
    public const string AiManagerSectionName = "AiManager";

    /// <summary>
    /// The claim that carries the roles of the caller.
    /// </summary>
    public const string RoleClaimType = "role";

    public static IServiceCollection AddWorkflowManagerApi(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment,
        bool migrateOnly = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var connectionString = configuration.GetConnectionString("WorkflowManager")
            ?? throw new InvalidOperationException(
                "The connection string 'WorkflowManager' is not configured.");

        // The shape of the deployment decides three things: whether the platform has an AI
        // Manager at all, whether the dashboard of the scheduler is a route of the
        // deployment, and whether the runtime may bring the schema up. The deployment says
        // which shape it is, and the host reads it once.
        var profile = DeploymentProfileReader.Read(configuration);

        var aiManagerEnabled = profile == DeploymentProfile.Platform;

        // The run that brings the schema up serves no request: it needs no identity
        // provider, and it is the one run that may create the tables of the scheduler.
        // The deployment may ask for the run with its configuration, and the program asks
        // for it with its argument.
        migrateOnly = migrateOnly || MigrationRun.IsOnly(configuration);

        if (!aiManagerEnabled)
        {
            // A deployment that has no AI Manager must not name one: a key of the AI
            // Manager in the configuration of the deployment is a path out of the
            // platform that nobody decided on, and a typo in the name of the profile
            // would leave it there.
            EnsureNoAiManagerIsNamed(configuration);

            // The runtime of this deployment may not create anything: the schema is
            // brought up by a run of the migrator, with a role that may.
            if (!migrateOnly && configuration.GetValue("Database:ApplyMigrations", false))
            {
                throw new InvalidOperationException(
                    "The runtime of this deployment may not bring the schema up: set " +
                    "'Database:ApplyMigrations' to false and let the migrator run " +
                    "against the schema before the service starts.");
            }
        }

        // The trail of the platform may live in a database of its own: the sink, the store
        // of the logs and the job that brings their table up all talk to that database.
        // A deployment that does not name one keeps the logs next to the data of the
        // platform - an empty name is no name.
        var diagnosticLogs = DiagnosticLogConnection.Resolve(
            connectionString,
            configuration.GetConnectionString("WorkflowManagerLogs"),
            configuration.GetConnectionString("WorkflowManagerLogsMaintenance"));

        var logConnectionString = diagnosticLogs.ConnectionString;

        // The connection that removes the old logs: it needs a role that may delete, and
        // that is the role of the platform and not the role of the sink.
        var logMaintenanceConnectionString = diagnosticLogs.MaintenanceConnectionString;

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
        // The symmetric key is only for development, and a run that brings the schema up
        // serves no request at all: it needs no identity provider.
        if (!string.IsNullOrWhiteSpace(signingKey) && !environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "The symmetric signing key is only for development. A deployment authenticates through the authority of its identity provider.");
        }

        if (!migrateOnly &&
            string.IsNullOrWhiteSpace(authority) &&
            string.IsNullOrWhiteSpace(signingKey))
        {
            throw new InvalidOperationException(
                "The authentication of the platform is not configured: set 'Authentication:Authority'.");
        }

        // The host owns the scheduler's storage, so the dashboard, the worker and the
        // adapter all use the same one. The workers ask the storage for work every few
        // seconds: how often is a decision of the deployment.
        //
        // The schema of the scheduler is prepared by the deployment that is allowed to
        // create it: a runtime that may not create anything finds the tables of the
        // scheduler already there, and the run of the migrator is the one that put them
        // there.
        var storageOptions = new PostgreSqlStorageOptions
        {
            PrepareSchemaIfNecessary = configuration.GetValue(
                "Jobs:PrepareSchemaIfNecessary",
                profile == DeploymentProfile.Platform || migrateOnly),
            QueuePollInterval = configuration.GetValue("Jobs:QueuePollInterval", TimeSpan.FromSeconds(15)),
        };

        var storage = new PostgreSqlStorage(
            new NpgsqlConnectionFactory(connectionString, storageOptions),
            storageOptions);

        services.AddWorkflowManagerApplication(aiManagerEnabled);

        // The window of the warning of the service level of the tasks is a value of the
        // deployment: the baseline names the service levels and not the window, and a
        // deployment that wants another window writes another one. The registration of
        // the Application layer is **replaced**, and not shadowed: the window of the
        // deployment is the window the platform uses.
        var slaWindow = configuration.GetValue(
            "Tasks:SlaWarningWindowHours",
            TaskSlaPolicy.DefaultWarningWindowHours);

        if (slaWindow <= 0)
        {
            // A window of no hours makes every task with a deadline late before it is
            // late: the deployment is refused **while the container is built**, and not
            // at the first task that is read.
            throw new InvalidOperationException(
                "The window of the warning of the service level of the tasks " +
                "('Tasks:SlaWarningWindowHours') must be more than zero.");
        }

        services.Replace(
            ServiceDescriptor.Singleton(new TaskSlaPolicy(TimeSpan.FromHours(slaWindow))));

        // The connection that keeps the partitions of the audit trail in step with the
        // calendar: PostgreSQL refuses a partition of a table a role does not own, so the
        // role of this connection must own the trail. The run that brings the schema up
        // uses the platform's own connection - the role of it owns the schema - and the
        // maintenance connection is named only by the runtime of a split deployment.
        var auditMaintenanceConnectionString = migrateOnly
            ? null
            : configuration.GetConnectionString("WorkflowManagerAuditMaintenance");

        services.AddWorkflowManagerInfrastructure(
            connectionString,
            aiManagerEnabled ? ReadAiManagerOptions(configuration) : null,
            ReadSmtpOptions(configuration),
            logConnectionString,
            logMaintenanceConnectionString,
            auditMaintenanceConnectionString,
            ReadDatabaseRoles(configuration));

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

        // The audiences a token may be issued for. The identity provider issues a token
        // for more than one audience - the backend-for-frontend and the platform - so the
        // platform validates the token against the list and not against a single audience
        // (CMS-P1-TS-001 §3). The single audience is the fallback for a deployment that
        // names one and no list. An entry that is empty or whitespace is not an audience:
        // a deployment that names none leaves the list empty, and the fallback is used.
        var validAudiences = configuration
            .GetSection("Authentication:ValidAudiences")
            .Get<string[]>()?
            .Where(audience => !string.IsNullOrWhiteSpace(audience))
            .ToArray() ?? [];

        // The tolerance of the clock: the hosts are NTP-synced and the skew is tight on
        // purpose (§3, deliberately tighter than the ±300 s of the ai-manager). A token
        // that is a little early or a little late is still accepted.
        var clockSkew = TimeSpan.FromSeconds(
            configuration.GetValue("Authentication:ClockSkewSeconds", 60));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = authority;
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

                // The token validation parameters are set by hand: the audience and the
                // skew are the platform's own, and the post-configure of the handler must
                // not add an audience of its own. When the list of audiences is set, the
                // single audience is left null, so the post-configure has nothing to copy
                // and no second audience is validated against.
                if (validAudiences.Length > 0)
                {
                    options.Audience = null;
                }
                else
                {
                    options.Audience = audience;
                }

                var tokenValidation = new TokenValidationParameters
                {
                    ValidateIssuer = !string.IsNullOrWhiteSpace(authority),
                    ValidateAudience = validAudiences.Length > 0 || !string.IsNullOrWhiteSpace(audience),
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ClockSkew = clockSkew,
                };

                if (validAudiences.Length > 0)
                {
                    tokenValidation.ValidAudiences = validAudiences;
                }
                else if (!string.IsNullOrWhiteSpace(audience))
                {
                    tokenValidation.ValidAudience = audience;
                }

                if (!string.IsNullOrWhiteSpace(signingKey))
                {
                    // A symmetric key is only for local development and for the tests; a
                    // deployment uses the authority of the identity provider.
                    tokenValidation.IssuerSigningKey = new SymmetricSecurityKey(
                        System.Text.Encoding.UTF8.GetBytes(signingKey));
                }

                // When the authority is set and no symmetric key is, the issuer and the
                // signing keys are left null: the handler fills them from the discovery of
                // the authority.
                options.TokenValidationParameters = tokenValidation;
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

            // The administration of a tenant: the users, the groups, the permissions and
            // the settings. The service principal of the backend-for-frontend carries
            // none of these roles (D13).
            options.AddPolicy(AdminPortalPolicy.Name, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => AdminPortalPolicy.IsSatisfiedBy(context.User)));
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
    /// The roles of a deployment that splits its database: the role the platform runs
    /// with, the role the sink of the logs writes with, the role that brings the schema
    /// up, and the role that keeps the partitions of the audit trail in step with the
    /// calendar.
    /// </summary>
    /// <remarks>
    /// The deployment creates the roles; the run of the migrator grants them their
    /// rights. A deployment that names no role is not split, and nobody is granted
    /// anything by the platform.
    /// </remarks>
    private static DatabaseRoleGrants ReadDatabaseRoles(IConfiguration configuration)
    {
        var runtimeRole = configuration["Database:RuntimeRole"];
        var logsRole = configuration["Database:LogsRole"];
        var migratorRole = configuration["Database:MigratorRole"];
        var auditMaintainerRole = configuration["Database:AuditMaintainerRole"];

        if (string.IsNullOrWhiteSpace(runtimeRole) && string.IsNullOrWhiteSpace(logsRole) &&
            string.IsNullOrWhiteSpace(migratorRole) && string.IsNullOrWhiteSpace(auditMaintainerRole))
        {
            return DatabaseRoleGrants.None;
        }

        return new DatabaseRoleGrants(runtimeRole, logsRole, migratorRole, auditMaintainerRole);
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
    /// Refuses a deployment that has no AI Manager and names one anyway.
    /// </summary>
    /// <remarks>
    /// The keys are read as they are written: a key of the section that carries no value
    /// is not a name, and a deployment that keeps the place of a key empty is free of it.
    /// </remarks>
    private static void EnsureNoAiManagerIsNamed(IConfiguration configuration)
    {
        var section = configuration.GetSection("AiManager");

        var named = section.GetChildren()
            .Where(child => !string.IsNullOrWhiteSpace(child.Value))
            .Select(child => $"{AiManagerSectionName}:{child.Key}")
            .ToArray();

        if (named.Length == 0)
        {
            return;
        }

        throw new InvalidOperationException(
            "The deployment has no AI Manager, but it names one: " + string.Join(", ", named) +
            ". A deployment of the Correspondence Management System asks the AI Manager for " +
            "itself, and the platform must not hold a second path to it.");
    }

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

    /// <summary>
    /// The relay the mail of the CMS is carried out to, or <c>null</c> when the
    /// deployment names no relay.
    /// </summary>
    /// <remarks>
    /// A deployment without a relay registers no transport: the outbox then holds its
    /// messages instead of marking them as carried out and losing them.
    /// </remarks>
    private static SmtpOptions? ReadSmtpOptions(IConfiguration configuration)
    {
        var host = configuration["Smtp:Host"];

        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        return new SmtpOptions
        {
            Host = host,
            Port = configuration.GetValue("Smtp:Port", 25),
            EnableSsl = configuration.GetValue("Smtp:EnableSsl", false),
            From = configuration["Smtp:From"] ?? "noreply@localhost",
            UserName = configuration["Smtp:UserName"],
            Password = configuration["Smtp:Password"],
            TimeoutSeconds = configuration.GetValue("Smtp:TimeoutSeconds", 30),
        };
    }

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
