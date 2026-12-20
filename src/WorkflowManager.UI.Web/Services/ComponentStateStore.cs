using Microsoft.AspNetCore.Components;

namespace WorkflowManager.UI.Web.Services;

/// <summary>
/// The state of the page that outlives the render: the values a component writes while the
/// page is prerendered and reads back when the circuit starts.
/// </summary>
/// <remarks>
/// The state of the framework is the only way to carry a value from the prerender into the
/// circuit, and it cannot be replaced in a test. The portal talks to this store instead,
/// so the values that travel with the page can be read in a test.
/// </remarks>
public interface IComponentStateStore
{
    /// <summary>
    /// Reads a value the prerender left behind.
    /// </summary>
    bool TryTakeFromJson<T>(string key, out T? value);

    /// <summary>
    /// Registers a callback that runs when the state of the page is written.
    /// </summary>
    void RegisterOnPersisting(Func<Task> callback);

    /// <summary>
    /// Writes a value into the state of the page.
    /// </summary>
    void PersistAsJson<T>(string key, T value);
}

/// <summary>
/// The store of the page, over the state of the framework.
/// </summary>
public sealed class ComponentStateStore(PersistentComponentState state) : IComponentStateStore
{
    public bool TryTakeFromJson<T>(string key, out T? value) => state.TryTakeFromJson(key, out value);

    public void RegisterOnPersisting(Func<Task> callback) => state.RegisterOnPersisting(callback);

    public void PersistAsJson<T>(string key, T value) => state.PersistAsJson(key, value);
}
