using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// The shell of the portal: the assets every page needs.
/// </summary>
public class AppLayoutTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public AppLayoutTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });
    }

    /// <summary>
    /// The stylesheet and the script of MudBlazor are part of the shell of the portal:
    /// without the script the dropdowns, the popovers, the dialogs and the messages of
    /// MudBlazor do not work in a browser.
    /// </summary>
    [Fact]
    public async Task The_shell_carries_the_stylesheet_and_the_script_of_MudBlazor()
    {
        var response = await _client.GetAsync("/not-found");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("_content/MudBlazor/MudBlazor.min.css", html);
        Assert.Contains("_content/MudBlazor/MudBlazor.min.js", html);
    }
}
