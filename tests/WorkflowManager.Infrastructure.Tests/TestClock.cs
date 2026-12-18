using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The clock of the tests: a fixed moment, so a test does not depend on the machine it
/// runs on.
/// </summary>
public sealed class TestClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; } = now;
}
