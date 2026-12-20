using Microsoft.Extensions.Caching.Memory;

namespace WorkflowManager.UI.Web.Services;

/// <summary>
/// Hands the access token of the signed-in user from the request that started the circuit
/// to the circuit itself, without writing the token into the page.
/// </summary>
/// <remarks>
/// The prerendered page is delivered to the browser, so anything written into it can be
/// read by everyone who has it: the token stays in the memory of the server and only an
/// opaque handle travels with the page. A handle is good once - it is taken away when it
/// is read - and it is good for a minute.
/// </remarks>
public sealed class CircuitTokenHandoff
{
    /// <summary>How long a handle waits to be read.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private readonly IMemoryCache _cache;

    public CircuitTokenHandoff(IMemoryCache cache) => _cache = cache;

    /// <summary>
    /// Keeps the token in the memory of the server and answers with the handle that
    /// stands for it.
    /// </summary>
    public string Store(string token)
    {
        var handle = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

        _cache.Set(handle, token, Lifetime);

        return handle;
    }

    /// <summary>
    /// Reads the token behind a handle and takes the handle away: a handle that was read
    /// once cannot be read again.
    /// </summary>
    public bool TryConsume(string handle, out string? token)
    {
        token = null;

        if (string.IsNullOrWhiteSpace(handle) || !_cache.TryGetValue(handle, out string? stored))
        {
            return false;
        }

        _cache.Remove(handle);

        if (string.IsNullOrWhiteSpace(stored))
        {
            return false;
        }

        token = stored;

        return true;
    }
}
