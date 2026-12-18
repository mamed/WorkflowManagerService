using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;
using WorkflowManager.Client.Contracts;
using WorkflowManager.Client.Contracts.Security;
using WorkflowManager.UI.Web.Components.Pages;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// The administration console of the portal: the groups of the tenant, the editor of the
/// access control and the trail of the tenant.
/// </summary>
public class AdminPageTests : TestContext
{
    private readonly StubServiceHandler _service = new(request => Answer(request.RequestUri?.AbsolutePath ?? string.Empty));

    /// <summary>
    /// The answer of the service, per path.
    /// </summary>
    private static string Answer(string path) => path switch
    {
        "/api/v1/users-groups/groups" => "{\"items\":[],\"pageNumber\":1,\"pageSize\":50,\"totalCount\":0}",
        "/api/v1/audit" => "{\"items\":[],\"pageNumber\":1,\"pageSize\":50,\"totalCount\":0}",
        "/api/v1/ai-invocations" => Invocations,
        "/api/v1/acl" => "{\"aclId\":\"1a5d0a14-2131-4e6f-b4d6-00a1b8a396ca\",\"entryCount\":1}",
        _ when path.StartsWith("/api/v1/acl", StringComparison.Ordinal) => "[]",
        _ => "{}",
    };

    /// <summary>
    /// The records of the calls the platform made to the AI Manager.
    /// </summary>
    private const string Invocations = """
    {
      "items": [
        {
          "invocationId": "7edeb7ad-8ffb-4b44-96c0-1990db911f4f",
          "instanceId": "a0c2c422-c9aa-4c41-b3a2-ff2abf8c140b",
          "stepKey": "manager-review",
          "taskType": "classification",
          "promptLength": 33,
          "modelId": "manager-review",
          "succeeded": true,
          "failureReason": null,
          "occurredAtUtc": "2026-12-18T03:34:41.4145585+00:00",
          "correlationId": "corr-ai"
        }
      ],
      "pageNumber": 1,
      "pageSize": 50,
      "totalCount": 1,
      "hasMore": false
    }
    """;

    public AdminPageTests()
    {
        // The components of MudBlazor call the browser; the test answers every call.
        JSInterop.Mode = JSRuntimeMode.Loose;

        Services.AddMudServices();

        var http = new HttpClient(_service) { BaseAddress = new Uri("https://portal.test/") };

        Services.AddSingleton(new WorkflowManagerClient(http));
    }

    [Fact]
    public void The_console_shows_the_editor_of_the_access_control()
    {
        var cut = RenderComponent<Admin>();

        // The editor of the list of a scope is there.
        Assert.Contains("The list of the scope", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Add the entry", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Save the list", cut.Markup, StringComparison.Ordinal);

        // The trail of the tenant is there.
        Assert.Contains("The audit trail", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void The_console_reads_the_groups_and_the_trail_of_the_tenant()
    {
        RenderComponent<Admin>();

        var paths = _service.Requests.Select(request => request.Path).ToArray();

        Assert.Contains("/api/v1/users-groups/groups", paths);
        Assert.Contains("/api/v1/audit", paths);
    }

    /// <summary>
    /// The records of the calls the platform made to the AI Manager: the console reads them
    /// and shows them, so an operator sees what the platform asked and how it went.
    /// </summary>
    [Fact]
    public void The_console_reads_and_shows_the_invocations_of_the_ai_manager()
    {
        var cut = RenderComponent<Admin>();

        // The records are read.
        Assert.Contains("/api/v1/ai-invocations", _service.Requests.Select(request => request.Path));

        // The record is shown: the step that asked, the work, the model and the outcome.
        Assert.Contains("The invocations of the AI Manager", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("manager-review", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("classification", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Succeeded", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// The editor of the access control offers every permission the platform knows: a
    /// permission that is not offered can never be granted through the console.
    /// </summary>
    [Fact]
    public void The_editor_offers_every_permission_of_the_platform()
    {
        var cut = RenderComponent<Admin>();

        var offered = cut.FindComponents<MudSelectItem<string>>()
            .Select(item => item.Instance.Value)
            .ToArray();

        Assert.Equal(
            PermissionKeys.All.OrderBy(key => key, StringComparer.Ordinal),
            offered.OrderBy(key => key, StringComparer.Ordinal));
    }

    /// <summary>
    /// The editor of the access control: an entry is added and the list is saved.
    /// </summary>
    [Fact]
    public void The_console_saves_the_list_of_the_scope()
    {
        var cut = RenderComponent<Admin>();

        // The subject of the new entry.
        var subject = cut.FindComponents<MudTextField<string>>()
            .First(field => field.Instance.Label == "Subject id");

        subject.Find("input").Change("user-2");

        // The entry is added to the list that is edited.
        cut.FindAll("button").Single(button => button.TextContent.Contains("Add the entry", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() => Assert.Contains("user-2", cut.Markup, StringComparison.Ordinal));

        // The list is saved with the entry in it.
        cut.FindAll("button").Single(button => button.TextContent.Contains("Save the list", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() =>
        {
            var save = _service.Requests.Single(request => request.Method == "PUT" && request.Path == "/api/v1/acl");

            Assert.Contains("user-2", save.Body, StringComparison.Ordinal);
            Assert.Contains("Workflow.Instance.Read", save.Body, StringComparison.Ordinal);
        });
    }
}
