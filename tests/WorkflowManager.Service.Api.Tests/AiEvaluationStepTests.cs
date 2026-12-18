using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The step that asks the AI Manager for an evaluation. The platform asks and interprets
/// the answer; it never says which model is to answer.
/// </summary>
public class AiEvaluationStepTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private readonly ApiFactory _factory;

    public AiEvaluationStepTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync()
    {
        _factory.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task A_step_asks_the_ai_manager_for_an_evaluation()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Advance");

        var instanceId = await StartAnInstanceAsync(client);

        var response = await client.PostAsJsonAsync(
            $"/api/v1/workflow-instances/{instanceId}/advance",
            new
            {
                stepKey = "manager-review",
                aiEvaluation = new
                {
                    prompt = "Is this invoice within the limit?",
                    taskType = "classification",
                    context = new Dictionary<string, string?> { ["invoice"] = "1042" },
                },
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var answer = JsonSerializer.Deserialize<JsonElement>(body);

        // The answer of the AI Manager is in the answer of the request.
        var evaluation = answer.GetProperty("aiEvaluation");

        Assert.True(evaluation.GetProperty("succeeded").GetBoolean());
        Assert.Equal("the invoice is within the limit", evaluation.GetProperty("output").GetString());
        Assert.Equal("a-small-model", evaluation.GetProperty("modelId").GetString());

        // The AI Manager was asked what the workflow knows about the work.
        var asked = Assert.Single(AiManager().Requests);

        Assert.Equal("Is this invoice within the limit?", asked.Prompt);
        Assert.Equal("classification", asked.TaskType);
        Assert.Equal("1042", asked.Context["invoice"]);
    }

    [PostgresFact]
    public async Task A_step_whose_evaluation_failed_fails_the_workflow()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Advance");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Read");

        var instanceId = await StartAnInstanceAsync(client);

        AiManager().Answer = new AiEvaluationResult
        {
            Succeeded = false,
            FailureReason = "the model is not available",
        };

        var response = await client.PostAsJsonAsync(
            $"/api/v1/workflow-instances/{instanceId}/advance",
            new
            {
                stepKey = "manager-review",
                aiEvaluation = new { prompt = "Is this invoice within the limit?" },
            });

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var answer = JsonSerializer.Deserialize<JsonElement>(body);

        // The step asked for an answer and did not get one: the workflow failed with the
        // reason the AI Manager gave. The status of the domain is a number on the wire.
        Assert.Equal((int)WorkflowStatus.Failed, answer.GetProperty("status").GetInt32());
        Assert.Equal(
            "the model is not available",
            answer.GetProperty("aiEvaluation").GetProperty("failureReason").GetString());

        var instances = _factory.Query(
            $"""select "Status", "FailureReason" from workflow_mgr.workflow_instances where "Id" = '{instanceId}';""");

        Assert.Equal("Failed", instances[0]["Status"]);
        Assert.Equal("the model is not available", instances[0]["FailureReason"]);
    }

    /// <summary>
    /// The invocations of the AI Manager are recorded in the outbox, and they are read
    /// through the API.
    /// </summary>
    [PostgresFact]
    public async Task The_invocations_of_the_ai_manager_are_read_through_the_api()
    {
        using var client = _factory.CreateAuthenticatedClient();

        await ApiTestData.GrantPermissionAsync("Workflow.Definition.Write");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Start");
        await ApiTestData.GrantPermissionAsync("Workflow.Instance.Advance");
        await ApiTestData.GrantPermissionAsync("Workflow.Audit.Read");

        var instanceId = await StartAnInstanceAsync(client);

        var advanced = await client.PostAsJsonAsync(
            $"/api/v1/workflow-instances/{instanceId}/advance",
            new
            {
                stepKey = "manager-review",
                aiEvaluation = new
                {
                    prompt = "Is this invoice within the limit?",
                    taskType = "classification",
                },
            });

        advanced.EnsureSuccessStatusCode();

        var response = await client.GetAsync("/api/v1/ai-invocations");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"The service answered with {(int)response.StatusCode}: {body}");

        var page = JsonSerializer.Deserialize<JsonElement>(body);

        var record = Assert.Single(page.GetProperty("items").EnumerateArray().ToArray());

        Assert.Equal(instanceId.ToString(), record.GetProperty("instanceId").GetString());
        Assert.Equal("manager-review", record.GetProperty("stepKey").GetString());
        Assert.Equal("classification", record.GetProperty("taskType").GetString());
        Assert.Equal("a-small-model", record.GetProperty("modelId").GetString());
        Assert.True(record.GetProperty("succeeded").GetBoolean());

        // The prompt is the caller's data: the record says how big it was, not what it said.
        Assert.Equal(33, record.GetProperty("promptLength").GetInt32());
        Assert.DoesNotContain("within the limit", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// Every property of the contract has a counterpart in the request of the service.
    /// </summary>
    /// <remarks>
    /// The client SDK sends the contract and the service reads its own request: a
    /// property of the contract that the service does not read is a property the client
    /// sets and the service ignores.
    /// </remarks>
    [PostgresFact]
    public void Every_property_of_the_contract_has_a_counterpart_in_the_request_of_the_service()
    {
        AssertContractFits(
            typeof(Client.Contracts.Workflows.AdvanceWorkflowStepRequest),
            typeof(WorkflowManager.Application.Workflows.AdvanceWorkflowStepRequest));

        AssertContractFits(
            typeof(Client.Contracts.AI.AiEvaluationInstruction),
            typeof(WorkflowManager.Application.Workflows.AiEvaluationInstruction));

        AssertContractFits(
            typeof(Client.Contracts.Workflows.AdvanceWorkflowStepResponse),
            typeof(WorkflowManager.Application.Workflows.AdvanceWorkflowStepResponse));
    }

    /// <summary>
    /// Every property of the contract is read by the service.
    /// </summary>
    private static void AssertContractFits(Type contract, Type request)
    {
        var contractProperties = contract.GetProperties().Select(property => property.Name).ToArray();

        var requestProperties = request.GetProperties().Select(property => property.Name).ToArray();

        Assert.All(
            contractProperties,
            name => Assert.True(
                requestProperties.Contains(name),
                $"The service does not read '{name}' of {contract.Name}."));
    }

    /// <summary>
    /// The AI Manager the host talks to.
    /// </summary>
    private FakeAiManagerClient AiManager() =>
        (FakeAiManagerClient)_factory.Services.GetRequiredService<IAiManagerClient>();

    /// <summary>
    /// Publishes a definition and starts an instance of it.
    /// </summary>
    private async Task<string> StartAnInstanceAsync(HttpClient client)
    {
        var definition = await client.PostAsJsonAsync("/api/v1/workflow-definitions", new
        {
            key = $"invoice-approval-{Guid.NewGuid()}",
            name = "Invoice approval",
            description = "An approval of an invoice.",
            definitionPayload = ApiTestData.Payload,
            tenantId = ApiFactory.TenantId,
        });

        var definitionBody = await definition.Content.ReadAsStringAsync();

        Assert.True(
            definition.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)definition.StatusCode}: {definitionBody}");

        var definitionId = JsonSerializer.Deserialize<JsonElement>(definitionBody)
            .GetProperty("id").GetString();

        var started = await client.PostAsJsonAsync("/api/v1/workflow-instances", new
        {
            definitionId,
            correlationId = "corr-ai",
            tenantId = ApiFactory.TenantId,
        });

        var startedBody = await started.Content.ReadAsStringAsync();

        Assert.True(
            started.StatusCode == HttpStatusCode.Created,
            $"The service answered with {(int)started.StatusCode}: {startedBody}");

        return JsonSerializer.Deserialize<JsonElement>(startedBody)
            .GetProperty("instanceId").GetString()!;
    }
}
