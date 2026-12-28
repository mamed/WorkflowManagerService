using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.HttpOverrides;
using MudBlazor.Services;
using WorkflowManager.Client.Contracts;
using WorkflowManager.UI.Web.Components;
using WorkflowManager.UI.Web.Health;
using WorkflowManager.UI.Web.Services;

// The health check of the image asks the portal over HTTP, so the probe runs in a
// process of its own and starts no service.
if (HealthProbe.IsRequested(args))
{
    return await HealthProbe.RunAsync(args, CancellationToken.None);
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();

// The portal talks to the platform only through the contracts.
var platformAddress = builder.Configuration["WorkflowManager:BaseAddress"] ?? "http://localhost:5052";

builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();

// The token of the signed-in user is handed over to the circuit through the memory of
// the server: the prerendered page never carries the token itself.
builder.Services.AddSingleton<CircuitTokenHandoff>();
builder.Services.AddScoped<ComponentStateStore>();
builder.Services.AddScoped<IComponentStateStore>(services => services.GetRequiredService<ComponentStateStore>());
builder.Services.AddScoped<CircuitTokenProvider>();
builder.Services.AddTransient<BearerTokenHandler>();
builder.Services.AddWorkflowManagerClient(new Uri(platformAddress))
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services.AddScoped<WorkflowHubConnection>();

var authority = builder.Configuration["Authentication:Authority"];
var clientId = builder.Configuration["Authentication:ClientId"];
var hasIdentityProvider = !string.IsNullOrWhiteSpace(authority) && !string.IsNullOrWhiteSpace(clientId);

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie();

if (hasIdentityProvider)
{
    builder.Services.AddAuthentication(options =>
        {
            // A page that needs a sign-in challenges the identity provider, and the
            // sign-out of the menu leaves it.
            options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
        })
        .AddOpenIdConnect(options =>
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

        // The metadata of the authority is read over TLS, unless the deployment says
        // otherwise: a local stack may have an identity provider of its own that speaks
        // plain HTTP.
        options.RequireHttpsMetadata = builder.Configuration.GetValue(
            "Authentication:RequireHttpsMetadata",
            true);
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
builder.Services.AddHealthChecks();

// The portal runs behind a proxy that ends TLS. The proxy says which scheme and which
// host the client used, and the portal believes it: without it the challenge of the
// identity provider carries the address of the container, and the client comes back to
// a place where nothing listens.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;

    // The proxies of the deployment are named in the configuration. The loopback is
    // trusted by default: it is the proxy of a local stack.
    foreach (var proxy in builder.Configuration.GetSection("Forwarded:KnownProxies").Get<string[]>() ?? [])
    {
        if (IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

// The forwarded headers come first: the redirect of TLS and the address of the
// challenge of the identity provider are built from the scheme and the host the client
// used, and not from the address of the container.
app.UseForwardedHeaders();

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

if (app.Configuration.GetValue("HttpsRedirection:Enabled", !app.Environment.IsDevelopment()))
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseAntiforgery();

app.UseAuthentication();
app.UseAuthorization();

// The sign-in and the sign-out of the portal: the identity provider is the one that
// knows the people of the organisation. Without one there is nobody to sign in.
if (hasIdentityProvider)
{
    app.MapGet("/auth/login", () => Results.Challenge(
        new AuthenticationProperties { RedirectUri = "/" },
        [OpenIdConnectDefaults.AuthenticationScheme]));

    app.MapGet("/auth/logout", () => Results.SignOut(
        new AuthenticationProperties { RedirectUri = "/" },
        [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));
}

// The path the image of the portal asks: the portal answers it when it is alive. The
// probe of the container reads the answer of the portal and not only its status code.
app.MapHealthChecks(HealthProbe.HealthPath, new()
{
    Predicate = _ => false,
});

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();

return 0;

/// <summary>
/// The entry point of the portal. It is a public type so the tests can host it.
/// </summary>
public partial class Program;
