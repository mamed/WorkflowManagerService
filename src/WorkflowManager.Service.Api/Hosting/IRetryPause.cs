namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// The pause between two tries of a background service.
/// </summary>
/// <remarks>
/// The pause is behind a port so a test can answer it without waiting: a test that waits
/// for a real delay is slow, and a slow test is a flaky test.
/// </remarks>
public interface IRetryPause
{
    Task WaitAsync(TimeSpan duration, CancellationToken cancellationToken);
}

/// <summary>
/// The pause of a service that waits for real.
/// </summary>
public sealed class TaskRetryPause : IRetryPause
{
    public Task WaitAsync(TimeSpan duration, CancellationToken cancellationToken) =>
        Task.Delay(duration, cancellationToken);
}
