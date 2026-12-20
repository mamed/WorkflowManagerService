using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Infrastructure.Observability;
using Xunit;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The database the host writes its diagnostic logs into.
/// </summary>
/// <remarks>
/// The configuration of the development names a database of its own for the logs, and a
/// test that wrote its logs there would fill the trail of a stack the test does not own.
/// The host of the tests therefore writes into the database of the tests.
/// </remarks>
public class DiagnosticLogConnectionTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public DiagnosticLogConnectionTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public void The_logs_of_the_host_are_written_into_the_database_of_the_tests()
    {
        var connection = _factory.Services.GetRequiredService<DiagnosticLogConnection>();

        Assert.Equal(TestDatabase.ConnectionString, connection.ConnectionString);
    }
}
