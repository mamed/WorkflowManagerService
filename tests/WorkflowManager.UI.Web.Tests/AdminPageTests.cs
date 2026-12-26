using System.Net;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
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
    private readonly StubServiceHandler _service;

    /// <summary>
    /// The chain of the access control, as the platform answers it. A test may replace it.
    /// </summary>
    private string _chain = "[]";

    /// <summary>
    /// The path of the list of the scope the console edits: the list of a resource is
    /// at the path of that resource, for the read and for the write.
    /// </summary>
    private const string TheListPath = "/api/v1/acl/WorkflowInstance/instance-1";

    /// <summary>
    /// The answer of the service, per path. The save of the list and the read of it
    /// share the path, and the method tells them apart.
    /// </summary>
    private string Answer(HttpRequestMessage request)
    {
        if (request.Method == HttpMethod.Put)
        {
            return _theSaveFails
                ?
                """
                {
                  "code": "ValidationFailed",
                  "message": "The list carries an entry without a subject.",
                  "correlationId": "corr-1"
                }
                """
                : "{\"aclId\":\"1a5d0a14-2131-4e6f-b4d6-00a1b8a396ca\",\"entryCount\":1}";
        }

        var path = request.RequestUri?.AbsolutePath ?? string.Empty;

        return path switch
        {
            "/api/v1/users-groups/groups" => "{\"items\":[],\"pageNumber\":1,\"pageSize\":50,\"totalCount\":0}",
            "/api/v1/audit" => "{\"items\":[],\"pageNumber\":1,\"pageSize\":50,\"totalCount\":0}",
            "/api/v1/ai-invocations" => Invocations,
            _ when path.StartsWith("/api/v1/acl", StringComparison.Ordinal) => _chain,
            _ => "{}",
        };
    }

    /// <summary>
    /// A chain with one list that inherits nothing from its parent scope.
    /// </summary>
    private const string ExplicitChain = """
    [
      {
        "id": "1a5d0a14-2131-4e6f-b4d6-00a1b8a396ca",
        "resourceType": "WorkflowInstance",
        "resourceId": "instance-1",
        "tenantId": "tenant-1",
        "scope": 2,
        "inheritFromParent": false,
        "entries": [
          {
            "id": "2b6e1b25-3242-5f70-85e7-11b2c9a4ad7b",
            "subjectType": 0,
            "subjectId": "user-1",
            "permissionKey": "Workflow.Instance.Read",
            "effect": 0,
            "precedence": 0
          }
        ]
      }
    ]
    """;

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

    /// <summary>
    /// The save of the list fails when the test says so: the console shows what the
    /// platform answered.
    /// </summary>
    private bool _theSaveFails;

    public AdminPageTests()
    {
        _service = new StubServiceHandler(
            Answer,
            request => _theSaveFails && request.Method == HttpMethod.Put
                ? HttpStatusCode.BadRequest
                : HttpStatusCode.OK);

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
    public async Task The_console_saves_the_list_of_the_scope()
    {
        var cut = RenderComponent<Admin>();

        // The list belongs to a resource: the console names the resource before it
        // saves the list of its scope.
        var resource = cut.FindComponents<MudTextField<string>>()
            .First(field => field.Instance.Label == "Resource id");

        resource.Find("input").Change("instance-1");

        // The subject of the new entry.
        var subject = cut.FindComponents<MudTextField<string>>()
            .First(field => field.Instance.Label == "Subject id");

        subject.Find("input").Change("user-2");

        // The entry is added to the list that is edited.
        await ClickAsync(cut, c => c.FindAll("button")
            .Single(button => button.TextContent.Contains("Add the entry", StringComparison.Ordinal)));

        cut.WaitForAssertion(() => Assert.Contains("user-2", cut.Markup, StringComparison.Ordinal));

        // The list is saved with the entry in it.
        await ClickAsync(cut, c => c.FindAll("button")
            .Single(button => button.TextContent.Contains("Save the list", StringComparison.Ordinal)));

        cut.WaitForAssertion(() =>
        {
            var save = _service.Requests.Single(request => request.Method == "PUT" && request.Path == TheListPath);

            Assert.Contains("user-2", save.Body, StringComparison.Ordinal);
            Assert.Contains("Workflow.Instance.Read", save.Body, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// A list that inherits nothing from its parent scope is saved as it was read: the
    /// editor does not make it inherit because it does not know better.
    /// </summary>
    [Fact]
    public async Task The_list_keeps_the_inheritance_it_was_read_with()
    {
        _chain = ExplicitChain;

        var cut = RenderComponent<Admin>();

        await ReadTheChainOfAsync(cut, "instance-1");

        cut.WaitForAssertion(() => Assert.Contains("user-1 (User)", cut.Markup, StringComparison.Ordinal));

        // The list is changed, so that it can be saved.
        var subject = cut.FindComponents<MudTextField<string>>()
            .First(field => field.Instance.Label == "Subject id");

        subject.Find("input").Change("user-2");

        await ClickAsync(cut, c => c.FindAll("button")
            .Single(button => button.TextContent.Contains("Add the entry", StringComparison.Ordinal)));

        cut.WaitForAssertion(() => Assert.Contains("user-2 (User)", cut.Markup, StringComparison.Ordinal));

        await ClickAsync(cut, c => c.FindAll("button")
            .Single(button => button.TextContent.Contains("Save the list", StringComparison.Ordinal)));

        cut.WaitForAssertion(() =>
        {
            var save = _service.Requests.Single(request => request.Method == "PUT" && request.Path == TheListPath);

            // Explicit is the first value of the enumeration.
            Assert.Contains("\"inheritance\":0", save.Body, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// An entry that was added and not saved has no id yet: taking one of them out takes
    /// only that one away.
    /// </summary>
    [Fact]
    public async Task Only_the_entry_that_was_clicked_is_taken_away()
    {
        _chain = ExplicitChain;

        var cut = RenderComponent<Admin>();

        await ReadTheChainOfAsync(cut, "instance-1");

        var subject = cut.FindComponents<MudTextField<string>>()
            .First(field => field.Instance.Label == "Subject id");

        foreach (var added in new[] { "user-2", "user-3" })
        {
            subject.Find("input").Change(added);

            await ClickAsync(cut, c => c.FindAll("button")
                .Single(button => button.TextContent.Contains("Add the entry", StringComparison.Ordinal)));

            cut.WaitForAssertion(() => Assert.Contains($"{added} (User)", cut.Markup, StringComparison.Ordinal));
        }

        // The button of the entry that was added last.
        await ClickAsync(cut, c => c.FindComponents<MudIconButton>().Last().Find("button"));

        cut.WaitForAssertion(() => Assert.DoesNotContain("user-3 (User)", cut.Markup, StringComparison.Ordinal));

        // The other entry is still there.
        Assert.Contains("user-2 (User)", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// The save of the list fails, and the console shows the operator the message the
    /// platform wrote - and not a message of its own.
    /// </summary>
    [Fact]
    public async Task The_console_shows_the_message_of_the_platform_when_the_save_fails()
    {
        _theSaveFails = true;

        var cut = RenderComponent<Admin>();

        await ReadTheChainOfAsync(cut, "instance-1");

        var subject = cut.FindComponents<MudTextField<string>>()
            .First(field => field.Instance.Label == "Subject id");

        subject.Find("input").Change("user-2");

        await ClickAsync(cut, c => c.FindAll("button")
            .Single(button => button.TextContent.Contains("Add the entry", StringComparison.Ordinal)));

        await ClickAsync(cut, c => c.FindAll("button")
            .Single(button => button.TextContent.Contains("Save the list", StringComparison.Ordinal)));

        cut.WaitForAssertion(() =>
            Assert.Contains(
                "The list carries an entry without a subject.",
                cut.Markup,
                StringComparison.Ordinal));
    }

    /// <summary>
    /// Reads the chain of a resource: the editor starts with what the platform answers.
    /// </summary>
    private static async Task ReadTheChainOfAsync(IRenderedComponent<Admin> cut, string resourceId)
    {
        var resource = cut.FindComponents<MudTextField<string>>()
            .First(field => field.Instance.Label == "Resource id");

        resource.Find("input").Change(resourceId);

        await ClickAsync(cut, c => c.FindAll("button")
            .Single(button => button.TextContent.Contains("Read the chain", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Finds the element and clicks it in one work item of the renderer. A re-render
    /// between the find and the click would leave the click with the handler id of a
    /// render tree that is gone (bUnit's UnknownEventHandlerIdException), which is what a
    /// slow runner shows. The click is awaited, so the markup is up to date afterwards.
    /// </summary>
    private static Task ClickAsync(
        IRenderedComponent<Admin> cut,
        Func<IRenderedComponent<Admin>, IElement> find) =>
        cut.InvokeAsync(() => find(cut).ClickAsync(new MouseEventArgs()));
}
