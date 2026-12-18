using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace WorkflowManager.Service.Api.Health;

/// <summary>
/// Checks that the platform's database answers. The readiness probe uses it; the liveness
/// probe does not, because a database that is down must not take the service down with it.
/// </summary>
public sealed class PostgresHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString = configuration.GetConnectionString("WorkflowManager");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return HealthCheckResult.Unhealthy("No connection string is configured.");
        }

        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            // A connection that opens is not a database that answers: the probe asks it
            // something, so a server that is up but not serving is told apart from one
            // that works.
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";

            await command.ExecuteScalarAsync(cancellationToken);

            return HealthCheckResult.Healthy();
        }
        catch (Exception failure)
        {
            return HealthCheckResult.Unhealthy("The database is not reachable.", failure);
        }
    }
}
