using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// The clock of the platform. The domain never reads the time itself, so the tests can
/// replace it.
/// </summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
