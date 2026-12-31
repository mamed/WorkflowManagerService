using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// Writes the host's own log to the test output, so a failing request says why.
/// </summary>
public sealed class ConsoleTestLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new ConsoleTestLogger(categoryName);

    public void Dispose()
    {
    }

    private sealed class ConsoleTestLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Console.WriteLine($"[{logLevel}] {category}: {formatter(state, exception)}");
        }
    }
}

/// <summary>
/// The API, hosted in memory against the local PostgreSQL.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>The key the tests sign their tokens with.</summary>
    public const string SigningKey = "test-signing-key-that-is-long-enough-for-hmac-sha256";

    public const string TenantId = "tenant-1";

    /// <summary>
    /// The audience the test tokens are issued for. The test host validates the audience
    /// against the list the identity provider issues tokens for - the backend-for-frontend
    /// and the platform - and the platform is one of them (CMS-P1-TS-001 §3).
    /// </summary>
    public const string DefaultAudience = "wfm";

    /// <summary>
    /// The cron the test host schedules the recurring jobs under: it never fires, so the
    /// jobs of the host do not run while a test works on the same tables. A test that
    /// reads the scheduled jobs has to look for this cron and not for the default one.
    /// </summary>
    public const string IdleCron = "0 0 1 1 *";

    /// <summary>
    /// How many requests a tenant may make in a minute. The tests need room, and the test
    /// of the limit needs a small number.
    /// </summary>
    public int PermitLimit { get; init; } = 1000;

    /// <summary>
    /// Whether the readiness of the service fails. The host answers the probe of the
    /// container with it, so a test can see what the container sees.
    /// </summary>
    public bool ReadyCheckFails { get; init; }

    /// <summary>
    /// The fault the engine of the host reports, so a test can break the drive of the
    /// engine and see what the platform does.
    /// </summary>
    public EngineFaultSwitch EngineFaults { get; } = new();

    /// <summary>
    /// The shape of the deployment the host runs in. A test that names one gets the host
    /// of that shape; a test that names none gets the platform on its own.
    /// </summary>
    public string? DeploymentProfile { get; init; }

    /// <summary>
    /// Whether the host answers for the AI Manager. A deployment that has no AI Manager
    /// has no client for it, and a test of that deployment says so.
    /// </summary>
    public bool RegistersFakeAiManager { get; init; } = true;

    private readonly string _connectionString;

    public ApiFactory()
    {
        TestDatabase.EnsureReady();
        _connectionString = TestDatabase.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // The host refuses a symmetric signing key outside development, and the tests
        // sign their tokens with one.
        builder.UseEnvironment("Development");

        builder.UseSetting("ConnectionStrings:WorkflowManager", _connectionString);

        // The logs of the host are written into the database of the tests and not into
        // the one of the deployment: the configuration of the development names a
        // database of its own, and a test that wrote its logs there would fill the
        // trail of a stack it does not own.
        builder.UseSetting("ConnectionStrings:WorkflowManagerLogs", _connectionString);
        builder.UseSetting("Authentication:SigningKey", SigningKey);
        builder.UseSetting("Authentication:RequireHttpsMetadata", "false");
        // The test host validates the audience: the identity provider issues tokens for
        // the backend-for-frontend and the platform, and the platform is one of them. A
        // token that carries an audience outside the list is refused with a 401.
        builder.UseSetting("Authentication:ValidAudiences:0", "cms-bff");
        builder.UseSetting("Authentication:ValidAudiences:1", DefaultAudience);
        builder.UseSetting("Cors:AllowedOrigins:0", "https://portal.example.test");
        builder.UseSetting("RateLimiting:PermitLimit", PermitLimit.ToString());

        if (!string.IsNullOrWhiteSpace(DeploymentProfile))
        {
            builder.UseSetting("Deployment:Profile", DeploymentProfile);
        }

        // The workers of the scheduler ask the storage for work often, and the scheduler
        // moves the jobs whose time has come into the queue often, so a test does not wait
        // for the round of the scheduler.
        builder.UseSetting("Jobs:QueuePollInterval", "00:00:01");
        builder.UseSetting("Jobs:SchedulePollingInterval", "00:00:01");

        // The recurring jobs of the platform do not run while the tests work on the same
        // tables: a job of the host would read and write them in the middle of a test,
        // and the test would see rows that belong to another one. The tests carry the
        // messages out themselves.
        //
        // Every job of the platform is idle here, and the round that drives the engine
        // again is one of them: it reads the workflows whose drive of the engine is open
        // and writes them, so a round that ran beside a test would take the row of a
        // workflow away from the request that owns it - and the request would answer
        // with a conflict.
        builder.UseSetting("Jobs:OutboxDispatchCron", IdleCron);
        builder.UseSetting("Jobs:SlaCheckCron", IdleCron);
        builder.UseSetting("Jobs:ApprovalExpiryCron", IdleCron);
        builder.UseSetting("Jobs:EngineSyncCron", IdleCron);

        builder.ConfigureLogging(logging => logging
            .AddProvider(new ConsoleTestLoggerProvider())
            .SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Warning));

        // The tests do not talk to an AI Manager: the host answers for it.
        builder.ConfigureServices(services =>
        {
            if (RegistersFakeAiManager)
            {
                services.AddSingleton<IAiManagerClient, FakeAiManagerClient>();
            }

            // The job of an upper system: the tenants may schedule it, like any other
            // job the platform can run. The jobs of the platform are the host's business.
            services.AddScoped<IWorkflowJobHandler, TestJobHandler>();

            // The engine of the host is wrapped and not replaced: a test that breaks the
            // drive of the engine still starts the workflow of the engine for real.
            services.AddSingleton(EngineFaults);

            var engine = services.Last(descriptor => descriptor.ServiceType == typeof(IWorkflowEngineAdapter));

            services.AddScoped<IWorkflowEngineAdapter>(provider => new FaultyEngineAdapter(
                (IWorkflowEngineAdapter)engine.ImplementationFactory!(provider),
                provider.GetRequiredService<EngineFaultSwitch>()));

            if (ReadyCheckFails)
            {
                // The readiness of the service is the readiness of its database: a check
                // that fails carries the tag of the readiness, so the probe of the
                // container sees it.
                services.AddHealthChecks().AddCheck(
                    "unreachable",
                    () => HealthCheckResult.Unhealthy("The database is not reachable."),
                    tags: ["ready"]);
            }
        });
    }

    /// <summary>
    /// A client that carries the token of a user.
    /// </summary>
    public HttpClient CreateAuthenticatedClient(
        string? userId = "user-1",
        string? tenantId = TenantId,
        string[]? roles = null,
        string[]? scopes = null,
        string? rolesClaimType = null,
        string[]? groups = null,
        IReadOnlyDictionary<string, string>? claims = null)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            CreateToken(userId, tenantId, roles, scopes, rolesClaimType, groups, claims));

        return client;
    }

    /// <summary>
    /// A token with the identity of a user.
    /// </summary>
    /// <param name="rolesClaimType">
    /// The claim the roles are written in. An identity provider writes them as "role" or
    /// as "roles", and the host has to read both.
    /// </param>
    /// <param name="claims">
    /// The claims of the directory: the unit of the user, the manager of the user and the
    /// rest of what the identity provider tells about a person.
    /// </param>
    public static string CreateToken(
        string? userId = "user-1",
        string? tenantId = TenantId,
        string[]? roles = null,
        string[]? scopes = null,
        string? rolesClaimType = null,
        string[]? groups = null,
        IReadOnlyDictionary<string, string>? extraClaims = null,
        string[]? audiences = null,
        DateTime? expiresAt = null)
    {
        var claims = new List<Claim>();

        if (!string.IsNullOrWhiteSpace(userId))
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, userId));
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
        }

        if (!string.IsNullOrWhiteSpace(tenantId))
        {
            claims.Add(new Claim("tenant_id", tenantId));
        }

        // The audience the token is issued for. The test host validates it against the
        // list the identity provider issues tokens for, so a token that carries an
        // audience outside that list is refused with a 401.
        foreach (var audience in audiences ?? new[] { DefaultAudience })
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Aud, audience));
        }

        foreach (var role in roles ?? [])
        {
            claims.Add(new Claim(rolesClaimType ?? "role", role));
        }

        foreach (var group in groups ?? [])
        {
            claims.Add(new Claim("groups", group));
        }

        foreach (var claim in extraClaims ?? new Dictionary<string, string>())
        {
            claims.Add(new Claim(claim.Key, claim.Value));
        }

        if (scopes is { Length: > 0 })
        {
            // The scope claim carries several scopes separated by spaces.
            claims.Add(new Claim("scope", string.Join(' ', scopes)));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
        var token = new JwtSecurityToken(
            claims: claims,
            expires: expiresAt ?? DateTime.UtcNow.AddHours(1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>
    /// Empties the platform tables, so a test never sees the rows of another one.
    /// </summary>
    public void ResetPlatformTables()
    {
        // The fake of the AI Manager is one for the whole assembly: a test that changes
        // its answer must not change it for the tests that run after it. A deployment of
        // the CMS has no AI Manager at all, so the client is read as it is registered and
        // not as it must be: there is nothing to reset when there is no client.
        if (Services.GetService<IAiManagerClient>() is FakeAiManagerClient aiManager)
        {
            aiManager.Reset();
        }

        // The fault of the engine belongs to the test that asked for it.
        EngineFaults.Reset();

        using var connection = new NpgsqlConnection(_connectionString);
        connection.Open();

        // The audit trail is appended and never changed: its triggers refuse a change
        // of a record and the emptying of the table. A test empties it all the same,
        // and it says so by turning the triggers off for the moment.
        Execute(connection, """ALTER TABLE "workflow_mgr"."audit_events" DISABLE TRIGGER ALL;""");

        Execute(connection, """DELETE FROM "workflow_mgr"."audit_events";""");

        Execute(connection, """
            TRUNCATE workflow_mgr.workflow_definitions, workflow_mgr.workflow_instances,
                     workflow_mgr.checkpoints, workflow_mgr.approval_tasks, workflow_mgr.acls,
                     workflow_mgr.aces, workflow_mgr.users, workflow_mgr.groups,
                     workflow_mgr.group_members, workflow_mgr.user_roles,
                     workflow_mgr.directory_users, workflow_mgr.directory_org_units,
                     workflow_mgr.ref_number_sequences, workflow_mgr.ref_number_allocations,
                     workflow_mgr.ref_number_idempotency,
                     workflow_mgr.export_jobs,
                     workflow_mgr.correspondences, workflow_mgr.attachments, workflow_mgr.notes,
                     workflow_mgr.transfers, workflow_mgr.correspondence_links,
                     workflow_mgr.correspondence_memberships, workflow_mgr.delegations,
                     workflow_mgr.ocr_jobs, workflow_mgr.ocr_pages,
                     workflow_mgr.ocr_search_index, workflow_mgr.ai_runs,
                     workflow_mgr.cms_tasks, workflow_mgr.approval_steps,
                     workflow_mgr.document_templates, workflow_mgr.document_template_versions,
                     workflow_mgr.graphspec_templates, workflow_mgr.graphspec_template_versions,
                     workflow_mgr.rendered_documents, workflow_mgr.rendered_document_locks,
                     workflow_mgr.signature_records, workflow_mgr.cms_audit_append_replay,
                     workflow_mgr.outbox_messages, workflow_mgr.system_settings,
                     workflow_mgr.email_outbox,
                     workflow_mgr.resource_fences, workflow_mgr.dispatch_leases CASCADE;
            """);

        Execute(connection, """ALTER TABLE "workflow_mgr"."audit_events" ENABLE TRIGGER ALL;""");
    }

    /// <summary>
    /// Runs a statement against the database of the tests.
    /// </summary>
    /// <param name="sql">The statement to run.</param>
    /// <param name="parameters">The parameters of the statement.</param>
    public void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = new NpgsqlConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;

        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        command.ExecuteNonQuery();
    }

    private static void Execute(NpgsqlConnection connection, string statement)
    {
        using var command = connection.CreateCommand();
        command.CommandText = statement;

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// The rows of a table, for the assertions.
    /// </summary>
    public IReadOnlyList<Dictionary<string, object?>> Query(string sql)
    {
        using var connection = new NpgsqlConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;

        using var reader = command.ExecuteReader();
        var rows = new List<Dictionary<string, object?>>();

        while (reader.Read())
        {
            var row = new Dictionary<string, object?>();
            for (var index = 0; index < reader.FieldCount; index++)
            {
                row[reader.GetName(index)] = reader.IsDBNull(index) ? null : reader.GetValue(index);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// Runs a statement against the database of the test, for the rows that no action of
    /// the platform writes yet.
    /// </summary>
    public void Execute(string sql)
    {
        using var connection = new NpgsqlConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Carries the messages of the outbox out to the clients.
    /// </summary>
    /// <remarks>
    /// The recurring job of the platform does this every ten seconds. A test does not wait
    /// for a round of the scheduler - and the job of the host must not run while the tests
    /// work on the same tables - so the test carries the messages out itself, through the
    /// job of the platform.
    /// </remarks>
    public async Task DispatchOutboxAsync()
    {
        using var scope = Services.CreateScope();

        var handler = scope.ServiceProvider
            .GetServices<IWorkflowJobHandler>()
            .Single(handler => handler.JobName == WorkflowJobNames.OutboxDispatch);

        await handler.ExecuteAsync(
            new Dictionary<string, string?>(),
            CancellationToken.None);
    }
}
