namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The clock the domain reads time from. Injected so tests never depend on wall-clock time.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
