namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The time the tests use, so nothing depends on the wall clock.
/// </summary>
public static class TestDatabaseConnection
{
    public static DateTimeOffset Now() => new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
}
