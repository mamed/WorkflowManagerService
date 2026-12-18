namespace WorkflowManager.UI.Web.Services;

/// <summary>
/// The access token of the signed-in user, kept for the life of the circuit.
/// </summary>
/// <remarks>
/// A Blazor circuit outlives the request that started it: by the time the circuit runs,
/// there is no request to read the token from. The token is captured once, while the
/// request is still there, and it is kept here for the calls that follow.
/// </remarks>
public sealed class CircuitTokenProvider
{
    private string? _accessToken;

    /// <summary>The access token of the caller, when there is one.</summary>
    public string? AccessToken => _accessToken;

    public void Set(string? accessToken) => _accessToken = accessToken;

    public void Clear() => _accessToken = null;
}
