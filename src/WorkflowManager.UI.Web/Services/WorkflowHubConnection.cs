using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using WorkflowManager.Client.Contracts.Events;
using WorkflowManager.UI.Web.Services;

namespace WorkflowManager.UI.Web.Services;

/// <summary>
/// The live channel of the platform. The connection follows the events of the tenant of
/// the signed-in user, so the inbox updates without a poll.
/// </summary>
public sealed class WorkflowHubConnection(
    CircuitTokenProvider tokenProvider,
    IHttpContextAccessor httpContextAccessor,
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<WorkflowHubConnection> logger)
    : IAsyncDisposable
{
    /// <summary>
    /// How many events are kept. The list is the newest ones, so the console shows what
    /// just happened.
    /// </summary>
    private const int MaxEvents = 100;

    private readonly object _gate = new();

    private readonly List<WorkflowEvent> _events = [];

    private HubConnection? _connection;

    /// <summary>
    /// The events that arrived, newest first.
    /// </summary>
    /// <remarks>
    /// The list is a snapshot: the events arrive on the thread of the connection, and a
    /// page that reads the list while one arrives does not see a list that changes under
    /// it.
    /// </remarks>
    public IReadOnlyList<WorkflowEvent> Events
    {
        get
        {
            lock (_gate)
            {
                return _events.ToArray();
            }
        }
    }

    /// <summary>
    /// Whether the live channel is connected.
    /// </summary>
    public bool IsConnected => _connection is { State: HubConnectionState.Connected };

    /// <summary>
    /// Raised when an event arrives, so the pages can refresh themselves.
    /// </summary>
    public event Func<WorkflowEvent, Task>? OnEvent;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            return;
        }

        var baseAddress = (configuration["WorkflowManager:BaseAddress"] ?? "http://localhost:5050")
            .TrimEnd('/');

        var connection = new HubConnectionBuilder()
            .WithUrl($"{baseAddress}{WorkflowHubContract.Path}", options =>
                options.HttpMessageHandlerFactory = _ => new BearerTokenHandler(
                    tokenProvider,
                    httpContextAccessor,
                    configuration,
                    environment)
                {
                    // The handler is built outside the pipeline, so it needs its own.
                    InnerHandler = new HttpClientHandler(),
                })
            .WithAutomaticReconnect()
            .Build();

        // The events of the contract share one method, so the payload says which event it
        // carries: a client that knows one shape would read every event as that one.
        connection.On<JsonElement>(WorkflowHubContract.ReceiveMethod, payload =>
        {
            WorkflowEvent received;

            try
            {
                received = WorkflowEventReader.Read(payload);
            }
            catch (Exception failure)
            {
                // A payload the platform does not send is not a reason to lose the
                // connection: the event is skipped and the channel stays up.
                logger.LogWarning(failure, "An event of the platform could not be read.");
                return Task.CompletedTask;
            }

            lock (_gate)
            {
                _events.Insert(0, received);

                if (_events.Count > MaxEvents)
                {
                    _events.RemoveAt(_events.Count - 1);
                }
            }

            if (OnEvent is not null)
            {
                return OnEvent(received);
            }

            return Task.CompletedTask;
        });

        connection.Closed += async _ =>
        {
            logger.LogWarning("The live channel closed; it reconnects on its own.");
            await Task.CompletedTask;
        };

        connection.Reconnected += async _ =>
        {
            // The connection comes back without the groups it had: the caller has to
            // join them again, or it hears nothing.
            logger.LogInformation("The live channel is back; it joins the groups of the caller again.");

            try
            {
                await SubscribeAsync(CancellationToken.None);
            }
            catch (Exception failure)
            {
                logger.LogWarning(failure, "The live channel could not join the groups of the caller.");
            }
        };

        try
        {
            await connection.StartAsync(cancellationToken);
        }
        catch (Exception failure)
        {
            logger.LogError(failure, "The live channel could not be started.");

            // The connection that did not start is closed: it is of no use to anyone.
            await connection.DisposeAsync();

            throw;
        }

        // The connection is kept only once it is up: a caller that asks whether the
        // channel is there gets an answer that is true.
        _connection = connection;
    }

    /// <summary>
    /// Joins the groups of the caller.
    /// </summary>
    public async Task SubscribeAsync(CancellationToken cancellationToken)
    {
        var connection = _connection;

        if (connection is null)
        {
            return;
        }

        await connection.InvokeAsync(WorkflowHubContract.SubscribeMethod, cancellationToken);
    }

    /// <summary>
    /// Closes the live channel. The connection lives in the scope of the circuit, and a
    /// channel that is left open outlives it.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        var connection = _connection;

        if (connection is null)
        {
            return;
        }

        _connection = null;

        await connection.DisposeAsync();
    }
}
