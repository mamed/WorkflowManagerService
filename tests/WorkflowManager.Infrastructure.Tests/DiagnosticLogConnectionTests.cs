using WorkflowManager.Infrastructure.Observability;
using Xunit;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The database the diagnostic logs are written to.
/// </summary>
/// <remarks>
/// The logs may live in a database of their own, and a deployment that keeps the trail of
/// the platform apart from the data of the platform names that database. A deployment that
/// names none keeps the logs next to the data.
/// </remarks>
public class DiagnosticLogConnectionTests
{
    private const string Platform = "Host=localhost;Database=workflow_manager";

    private const string Elsewhere = "Host=logs.internal;Database=logs";

    [Fact]
    public void A_deployment_that_names_a_database_keeps_its_logs_there()
    {
        var connection = DiagnosticLogConnection.Resolve(Platform, Elsewhere);

        Assert.Equal(Elsewhere, connection.ConnectionString);
    }

    [Fact]
    public void A_deployment_that_names_no_database_keeps_the_logs_next_to_the_data()
    {
        var connection = DiagnosticLogConnection.Resolve(Platform, logConnectionString: null);

        Assert.Equal(Platform, connection.ConnectionString);
    }

    [Fact]
    public void An_empty_name_is_no_name()
    {
        // The configuration of the platform ships an empty value, and an empty connection
        // string is not a connection: the host would fail to start over a value nobody
        // meant to set.
        var connection = DiagnosticLogConnection.Resolve(Platform, "   ");

        Assert.Equal(Platform, connection.ConnectionString);
    }

    [Fact]
    public void The_data_of_the_platform_needs_a_connection()
    {
        Assert.Throws<ArgumentException>(() => DiagnosticLogConnection.Resolve(" ", Elsewhere));
    }
}
