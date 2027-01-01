using System.Reflection;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.ArchTests;

/// <summary>
/// A request that names no resource leaves no record in the trail.
/// </summary>
/// <remarks>
/// The behaviour of the trail writes one record per request and names the resource the
/// request touched. A request that touches no resource of its own - a list, a sweep, a
/// read of a whole collection - names an empty id, and the domain refused such an id:
/// the record was never created, the behaviour of the trail caught the failure of the
/// write, the request succeeded and the trail said nothing about it.
/// <para>
/// The rule is in the domain (the record carries a placeholder), and the requests name
/// the collection they really mean. This test keeps the second half of it honest: a
/// request names a resource - either the collection it belongs to, or the resource the
/// caller hands it.
/// </para>
/// </remarks>
public class AuditResourceTests
{
    [Fact]
    public void Every_request_names_a_resource()
    {
        var assembly = typeof(IRequestDispatcher).Assembly;

        var empty = assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract)
            .Where(type => typeof(IAuditableRequest).IsAssignableFrom(type))
            .Select(type => (Type: type, Property: type.GetProperty(nameof(IAuditableRequest.ResourceId))))
            .Where(entry => entry.Property is not null)
            .Select(entry => (entry.Type.Name, Value: ResourceOf(entry.Type, entry.Property!)))
            .Where(entry => string.IsNullOrWhiteSpace(entry.Value))
            .Select(entry => entry.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            empty.Length == 0,
            $"These requests name no resource at all: {string.Join(", ", empty)}. " +
            "A request that names no resource leaves a record that says nothing, so it has " +
            "to name the collection it belongs to, or the resource the caller hands it.");
    }

    /// <summary>
    /// The resource a request names, with the input of the caller filled in: the id of
    /// the resource a request touches comes from the caller, and a request that names a
    /// collection of its own names it whatever the caller sends.
    /// </summary>
    private static string? ResourceOf(Type type, PropertyInfo property)
    {
        var instance = Activator.CreateInstance(type)!;

        foreach (var input in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!input.CanWrite)
            {
                continue;
            }

            var value = ValueOf(input.PropertyType);

            if (value is not null)
            {
                try
                {
                    input.SetValue(instance, value);
                }
                catch (ArgumentException)
                {
                    // A property of a kind that carries no value of its own is left alone.
                }
            }
        }

        return property.GetValue(instance) as string;
    }

    /// <summary>
    /// A value of the kind of the property, one that is not empty: an id, a name, a
    /// number, a moment. A property of a kind that carries no value of its own is left
    /// alone.
    /// </summary>
    private static object? ValueOf(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;

        if (underlying == typeof(string))
        {
            return "resource-1";
        }

        if (underlying == typeof(Guid))
        {
            return Guid.NewGuid();
        }

        if (underlying == typeof(DateTime))
        {
            return new DateTime(2026, 12, 31, 9, 0, 0, DateTimeKind.Utc);
        }

        if (underlying == typeof(DateTimeOffset))
        {
            return new DateTimeOffset(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);
        }

        if (underlying.IsEnum)
        {
            return Enum.GetValues(underlying).GetValue(0);
        }

        if (underlying == typeof(bool))
        {
            return true;
        }

        if (underlying == typeof(byte) || underlying == typeof(sbyte) || underlying == typeof(short)
            || underlying == typeof(ushort) || underlying == typeof(int) || underlying == typeof(uint)
            || underlying == typeof(long) || underlying == typeof(ulong))
        {
            return Convert.ChangeType(1, underlying);
        }

        if (underlying == typeof(float))
        {
            return Convert.ChangeType(1, underlying);
        }

        if (underlying == typeof(double))
        {
            return Convert.ChangeType(1, underlying);
        }

        if (underlying == typeof(decimal))
        {
            return Convert.ChangeType(1, underlying);
        }

        return null;
    }
}
