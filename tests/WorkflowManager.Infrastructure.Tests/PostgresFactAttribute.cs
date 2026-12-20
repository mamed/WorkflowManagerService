using Xunit;
using Xunit.Sdk;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// A test that needs the local PostgreSQL. The test is skipped, not failed, when the
/// database is not reachable, so a developer without the container still gets a green run.
/// </summary>
/// <remarks>
/// The reachability of the server is asked for when the test runs and not when it is
/// discovered, so a run that filters the database tests out never opens a connection.
/// See <see cref="PostgresFactDiscoverer"/>.
/// </remarks>
[XunitTestCaseDiscoverer("WorkflowManager.Infrastructure.Tests.PostgresFactDiscoverer", "WorkflowManager.Infrastructure.Tests")]
public sealed class PostgresFactAttribute : FactAttribute
{
}

/// <summary>
/// A test that needs the local PostgreSQL and the Hangfire tables in it.
/// </summary>
[XunitTestCaseDiscoverer("WorkflowManager.Infrastructure.Tests.PostgresFactDiscoverer", "WorkflowManager.Infrastructure.Tests")]
public sealed class PostgresHangfireFactAttribute : FactAttribute
{
}
