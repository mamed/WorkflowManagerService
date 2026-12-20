using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.UI.Web.Components;
using WorkflowManager.UI.Web.Services;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// The bridge that carries the access token of the signed-in user from the request that
/// started the circuit into the circuit itself.
/// </summary>
public class AccessTokenBridgeTests : TestContext
{
    /// <summary>
    /// A token of the kind an identity provider hands out.
    /// </summary>
    private const string Token = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ1c2VyLTEifQ.c2lnbmF0dXJl";

    private readonly FakeComponentStateStore _state = new();

    public AccessTokenBridgeTests()
    {
        Services.AddSingleton<IComponentStateStore>(_state);
        Services.AddSingleton(new CircuitTokenHandoff(new MemoryCache(new MemoryCacheOptions())));
        Services.AddScoped<CircuitTokenProvider>();
        Services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = ContextWithToken(Token) });
    }

    /// <summary>
    /// The prerendered page is delivered to the browser, so the token of the user must
    /// not be written into it: only an opaque handle is, and the token stays in the
    /// memory of the server.
    /// </summary>
    [Fact]
    public async Task The_page_carries_a_handle_and_not_the_token()
    {
        var handoff = Services.GetRequiredService<CircuitTokenHandoff>();

        RenderComponent<AccessTokenBridge>();

        // The state of the page is written when the render ends.
        foreach (var callback in _state.Callbacks)
        {
            await callback();
        }

        var persisted = string.Join(" ", _state.Persisted.Values);

        Assert.DoesNotContain(Token, persisted, StringComparison.Ordinal);

        var handle = JsonSerializer.Deserialize<string>(_state.Persisted["workflow-manager.access-token-handle"]);

        Assert.False(string.IsNullOrWhiteSpace(handle));
        Assert.NotEqual(Token, handle);

        // The handle stands for the token, and only the server knows it.
        Assert.True(handoff.TryConsume(handle!, out var consumed));
        Assert.Equal(Token, consumed);
    }

    /// <summary>
    /// A handle that was read once cannot be read again: a page that is replayed does not
    /// hand the token over a second time.
    /// </summary>
    [Fact]
    public void A_handle_is_good_once()
    {
        var handoff = Services.GetRequiredService<CircuitTokenHandoff>();

        var handle = handoff.Store(Token);

        Assert.True(handoff.TryConsume(handle, out var first));
        Assert.Equal(Token, first);

        Assert.False(handoff.TryConsume(handle, out var second));
        Assert.Null(second);
    }

    /// <summary>
    /// A request that carries the token of the signed-in user.
    /// </summary>
    private static DefaultHttpContext ContextWithToken(string token)
    {
        var services = new ServiceCollection()
            .AddSingleton<IAuthenticationService>(new StubAuthenticationService(token))
            .BuildServiceProvider();

        return new DefaultHttpContext { RequestServices = services };
    }

    /// <summary>
    /// The authentication of a request whose user is signed in: the token is read from it.
    /// </summary>
    private sealed class StubAuthenticationService(string token) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            var properties = new AuthenticationProperties();

            properties.StoreTokens(
            [
                new AuthenticationToken { Name = "access_token", Value = token },
            ]);

            var principal = new ClaimsPrincipal(new ClaimsIdentity("test"));

            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, properties, scheme ?? "test")));
        }

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            => Task.CompletedTask;

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            => Task.CompletedTask;

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
            => Task.CompletedTask;

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            => Task.CompletedTask;
    }

    /// <summary>
    /// The state of the page: what the component writes into it and what it reads back.
    /// </summary>
    private sealed class FakeComponentStateStore : IComponentStateStore
    {
        public Dictionary<string, string> Persisted { get; } = new(StringComparer.Ordinal);

        public List<Func<Task>> Callbacks { get; } = [];

        public bool TryTakeFromJson<T>(string key, out T? value)
        {
            if (!Persisted.TryGetValue(key, out var json))
            {
                value = default;
                return false;
            }

            value = JsonSerializer.Deserialize<T>(json);
            return true;
        }

        public void RegisterOnPersisting(Func<Task> callback) => Callbacks.Add(callback);

        public void PersistAsJson<T>(string key, T value)
            => Persisted[key] = JsonSerializer.Serialize(value);
    }
}
