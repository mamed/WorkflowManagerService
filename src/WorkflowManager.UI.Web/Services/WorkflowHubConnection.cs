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
    private HubConnection? _connection;

    /// <summary>
    /// The events that arrived, newest first.
    /// </summary>
    public List<WorkflowEvent> Events { get; } = [];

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

        _connection = new HubConnectionBuilder()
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
        _connection.On<JsonElement>(WorkflowHubContract.ReceiveMethod, payload =>
        {
            var received = WorkflowEventReader.Read(payload);

            Events.Insert(0, received);

            if (Events.Count > 100)
            {
                Events.RemoveAt(Events.Count - 1);
            }

            if (OnEvent is not null)
            {
                return OnEvent(received);
            }

            return Task.CompletedTask;
        });

        _connection.Closed += async _ =>
        {
            logger.LogWarning("The live channel closed; it reconnects on its own.");
        };

        try
        {
            await _connection.StartAsync(cancellationToken);
        }
        catch (Exception failure)
        {
            logger.LogError(failure, "The live channel could not be started.");
            throw;
        }
    }

    /// <summary>
    /// Joins the groups of the caller.
    /// </summary>
    public async Task SubscribeAsync(CancellationToken cancellationToken)
    {
        if (_connection is null)
        {
            return;
        }

        await _connection.InvokeAsync(WorkflowHubContract.SubscribeMethod, cancellationToken);
    }

    /// <summary>
    /// Closes the live channel. The connection lives in the scope of the circuit, and a
    /// channel that is left open outlives it.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_connection is null)
        {
            return;
        }

        await _connection.DisposeAsync();

        _connection = null;
    }
}
