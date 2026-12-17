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
    IHttpContextAccessor httpContextAccessor,
    IConfiguration configuration,
    ILogger<WorkflowHubConnection> logger)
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
                options.HttpMessageHandlerFactory = _ => new BearerTokenHandler(httpContextAccessor, configuration)
                {
                    // The handler is built outside the pipeline, so it needs its own.
                    InnerHandler = new HttpClientHandler(),
                })
            .WithAutomaticReconnect()
            .Build();

        // The handler is registered for every event of the contract, and not for the
        // base one: the base is abstract, and a message cannot be read into an abstract
        // type - the events would be dropped without a word.
        _connection.On<WorkflowStatusChangedEvent>(WorkflowHubContract.ReceiveMethod, HandleAsync);
        _connection.On<CheckpointRecordedEvent>(WorkflowHubContract.ReceiveMethod, HandleAsync);
        _connection.On<ApprovalRequestedEvent>(WorkflowHubContract.ReceiveMethod, HandleAsync);
        _connection.On<ApprovalResolvedEvent>(WorkflowHubContract.ReceiveMethod, HandleAsync);
        _connection.On<ExecutiveAlertRaisedEvent>(WorkflowHubContract.ReceiveMethod, HandleAsync);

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
    /// Keeps an event that arrived and tells the pages about it.
    /// </summary>
    private async Task HandleAsync(WorkflowEvent received)
    {
        Events.Insert(0, received);

        if (Events.Count > 100)
        {
            Events.RemoveAt(Events.Count - 1);
        }

        if (OnEvent is not null)
        {
            await OnEvent(received);
        }
    }
}
