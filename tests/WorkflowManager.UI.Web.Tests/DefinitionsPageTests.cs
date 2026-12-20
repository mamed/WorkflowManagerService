using System.Net;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions;
using MudBlazor.Services;
using WorkflowManager.Client.Contracts;
using WorkflowManager.UI.Web.Components.Pages;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// The page of the definitions: a key that is published already is published again as a
/// new version of it, and a key that is not there yet is published as its first version.
/// </summary>
public class DefinitionsPageTests : TestContext
{
    private readonly StubServiceHandler _service;

    /// <summary>
    /// The definitions the tenant has. A test may replace them: a key that is in there is
    /// a key that is published already.
    /// </summary>
    private string _definitions = "{\"items\":[],\"pageNumber\":1,\"pageSize\":50,\"totalCount\":0}";

    public DefinitionsPageTests()
    {
        _service = new StubServiceHandler(Answer);

        // The components of MudBlazor call the browser; the test answers every call.
        JSInterop.Mode = JSRuntimeMode.Loose;

        Services.AddMudServices();

        var http = new HttpClient(_service) { BaseAddress = new Uri("https://portal.test/") };

        Services.AddSingleton(new WorkflowManagerClient(http));
    }

    /// <summary>
    /// The answer of the service: the list of the definitions, and the definition that a
    /// publication returns.
    /// </summary>
    private string Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;

        if (path == "/api/v1/workflow-definitions" && request.Method == HttpMethod.Get)
        {
            return _definitions;
        }

        if (path == "/api/v1/workflow-definitions")
        {
            return """
                {
                  "id": "11111111-1111-1111-1111-111111111111",
                  "key": "invoice-approval",
                  "version": 1,
                  "name": "Invoice Approval",
                  "description": "Two-step approval",
                  "isActive": true,
                  "serviceLevelMinutes": 60,
                  "tenantId": "tenant-1",
                  "createdAtUtc": "2026-12-17T12:00:00+00:00"
                }
                """;
        }

        return "{}";
    }

    [Fact]
    public void The_page_reads_the_definitions_of_the_tenant()
    {
        RenderComponent<Definitions>();

        Assert.Contains(
            "/api/v1/workflow-definitions",
            _service.Requests.Select(request => request.Path));
    }

    /// <summary>
    /// A key that the tenant has not published yet is published as its first version.
    /// </summary>
    [Fact]
    public async Task A_key_that_is_not_published_yet_is_published_as_a_new_definition()
    {
        var cut = RenderComponent<Definitions>();

        await FillAsync(cut, "Key", "invoice-approval");
        await FillAsync(cut, "Name", "Invoice Approval");

        await PublishAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var request = _service.Requests.Single(
                candidate => candidate.Path == "/api/v1/workflow-definitions" && candidate.Method == "POST");

            Assert.Contains("invoice-approval", request.Body, StringComparison.Ordinal);
            Assert.Contains("Invoice Approval", request.Body, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// A key that is published already is published again as a new version of it.
    /// </summary>
    [Fact]
    public async Task A_key_that_is_published_already_is_published_again_as_a_new_version()
    {
        _definitions = """
            {
              "items": [
                {
                  "id": "11111111-1111-1111-1111-111111111111",
                  "key": "invoice-approval",
                  "version": 1,
                  "name": "Invoice Approval",
                  "description": "Two-step approval",
                  "isActive": true,
                  "tenantId": "tenant-1",
                  "createdAtUtc": "2026-12-17T12:00:00+00:00"
                }
              ],
              "pageNumber": 1,
              "pageSize": 50,
              "totalCount": 1
            }
            """;

        var cut = RenderComponent<Definitions>();

        await FillAsync(cut, "Key", "invoice-approval");
        await FillAsync(cut, "Name", "Invoice Approval");

        await PublishAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var request = _service.Requests.Single(
                candidate => candidate.Path == "/api/v1/workflow-definitions" && candidate.Method == "PUT");

            Assert.Contains("invoice-approval", request.Body, StringComparison.Ordinal);
        });

        // The new definition was not published as a second one.
        Assert.DoesNotContain(
            _service.Requests,
            candidate => candidate.Path == "/api/v1/workflow-definitions" && candidate.Method == "POST");
    }

    /// <summary>
    /// The description and the service level of the definition travel with the request.
    /// </summary>
    [Fact]
    public async Task The_description_and_the_service_level_are_published_with_the_definition()
    {
        var cut = RenderComponent<Definitions>();

        await FillAsync(cut, "Key", "invoice-approval");
        await FillAsync(cut, "Name", "Invoice Approval");
        await FillAsync(cut, "Description", "Two-step approval");

        var serviceLevel = cut.FindComponents<MudNumericField<int?>>().Single();
        serviceLevel.Find("input").Change("60");

        await PublishAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var request = _service.Requests.Single(
                candidate => candidate.Path == "/api/v1/workflow-definitions" && candidate.Method == "POST");

            Assert.Contains("Two-step approval", request.Body, StringComparison.Ordinal);
            Assert.Contains("60", request.Body, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// The editor starts with a payload the engine can read: a flowchart with one
    /// activity. A definition that is published from the portal is a workflow the engine
    /// can run.
    /// </summary>
    [Fact]
    public void The_editor_starts_with_a_payload_the_engine_can_read()
    {
        var cut = RenderComponent<Definitions>();

        var payload = cut.FindComponents<MudTextField<string>>()
            .Single(field => field.Instance.Label == "Definition payload")
            .Instance.GetState(field => field.Value);

        Assert.False(string.IsNullOrWhiteSpace(payload));

        var document = JsonDocument.Parse(payload!);
        var root = document.RootElement.GetProperty("root");

        Assert.Equal("Elsa.Flowchart", root.GetProperty("type").GetString());
        Assert.NotEmpty(root.GetProperty("activities").EnumerateArray());
    }

    /// <summary>Fills a field of the editor by its label.</summary>
    private static async Task FillAsync(IRenderedComponent<Definitions> cut, string label, string value)
    {
        var field = cut.FindComponents<MudTextField<string>>()
            .Single(candidate => candidate.Instance.Label == label);

        await cut.InvokeAsync(() => field.Find("input").Change(value));
    }

    /// <summary>Publishes the definition of the editor.</summary>
    private static Task PublishAsync(IRenderedComponent<Definitions> cut) =>
        cut.InvokeAsync(() => cut.FindAll("button")
            .Single(button => button.TextContent.Contains("Publish", StringComparison.Ordinal))
            .ClickAsync(new MouseEventArgs()));
}
