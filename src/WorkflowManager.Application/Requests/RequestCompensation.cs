namespace WorkflowManager.Application.Requests;

/// <summary>
/// The work of a request that has to be undone when the request does not go through.
/// </summary>
/// <remarks>
/// The engine keeps its own tables and writes them with its own transaction: the workflow
/// of the engine is alive while the platform's row is not. When the platform's request
/// fails - the row is not written, or the write of the row is refused - the workflow of
/// the engine would wait for a step that is never coming, so the work that was done
/// outside the platform's transaction is undone.
///
/// The compensations run once, and a compensation that fails does not hide the failure
/// that made it run: both are reported together.
/// </remarks>
public sealed class RequestCompensation
{
    private readonly List<Func<CancellationToken, Task>> _compensations = [];

    /// <summary>
    /// Registers what has to be undone when the request does not go through.
    /// </summary>
    public void Add(Func<CancellationToken, Task> compensation)
    {
        ArgumentNullException.ThrowIfNull(compensation);

        _compensations.Add(compensation);
    }

    /// <summary>
    /// Forgets the compensations without running them.
    /// </summary>
    /// <remarks>
    /// A request that committed has nothing to undo. The compensation lives in the scope of
    /// the request, and a scope may serve more than one request: a compensations of a
    /// committed request must not run for a later request that fails in the same scope.
    /// </remarks>
    public void Clear() => _compensations.Clear();

    /// <summary>
    /// Runs the compensations and forgets them: a compensation never runs twice.
    /// </summary>
    /// <remarks>
    /// The compensations are cleanup work, so they do not carry the token of the request:
    /// a caller that went away does not leave the workflow of the engine waiting. They run
    /// in the opposite order of the work they undo: the last thing that was done is the
    /// first thing that is undone.
    /// </remarks>
    /// <exception cref="AggregateException">
    /// One or more compensations failed. The failure of the request that made them run is
    /// not hidden by it.
    /// </exception>
    public async Task RunAsync()
    {
        if (_compensations.Count == 0)
        {
            return;
        }

        var registered = _compensations.ToArray();
        _compensations.Clear();

        var failures = new List<Exception>();

        for (var index = registered.Length - 1; index >= 0; index--)
        {
            try
            {
                await registered[index](CancellationToken.None);
            }
            catch (Exception failure)
            {
                failures.Add(failure);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                "The work of the request could not be undone.",
                failures);
        }
    }
}
