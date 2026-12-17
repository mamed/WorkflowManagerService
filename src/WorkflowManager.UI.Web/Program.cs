using MudBlazor.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using WorkflowManager.Client.Contracts;
using WorkflowManager.UI.Web.Components;
using WorkflowManager.UI.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();

// The portal talks to the platform only through the contracts.
var platformAddress = builder.Configuration["WorkflowManager:BaseAddress"] ?? "http://localhost:5050";

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<BearerTokenHandler>();
builder.Services.AddWorkflowManagerClient(new Uri(platformAddress))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services.AddScoped<WorkflowHubConnection>();

var authority = builder.Configuration["Authentication:Authority"];
var clientId = builder.Configuration["Authentication:ClientId"];

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie();

if (!string.IsNullOrWhiteSpace(authority) && !string.IsNullOrWhiteSpace(clientId))
{
    builder.Services.AddAuthentication().AddOpenIdConnect(options =>
    {
        options.Authority = authority;
        options.ClientId = clientId;
        options.ClientSecret = builder.Configuration["Authentication:ClientSecret"];
        options.ResponseType = "code";
        options.UsePkce = true;
        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");
        options.Scope.Add("offline_access");
        options.TokenValidationParameters.NameClaimType = "preferred_username";
    });
}
else
{
    // Without an identity provider the portal is open. The platform still checks the
    // permissions of the token that is sent, so nothing is reached that is not allowed.
    builder.Logging.AddSimpleConsole();
}

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

/// <summary>
/// The entry point of the portal. It is a public type so the tests can host it.
/// </summary>
public partial class Program;
