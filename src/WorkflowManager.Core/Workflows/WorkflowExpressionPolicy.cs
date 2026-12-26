namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The rule of the expressions of a definition (§2.1).
/// </summary>
/// <remarks>
/// An expression of a definition is code, and code runs inside the pod of the platform:
/// it must not read the filesystem, the environment, the network, the process, or the
/// container, and it must not reach a type by reflection. The rule is a **white list**:
/// every function the expression calls is one of the safe pure functions, and every
/// name that is not one of them is a name the expression may not carry.
/// <para>
/// The rule reads the expression and does not run it: an expression is data that the
/// engine reads, and the platform never evaluates it.
/// </para>
/// </remarks>
public static class WorkflowExpressionPolicy
{
    /// <summary>
    /// The functions an expression may call: pure functions of the data it carries.
    /// </summary>
    public static readonly IReadOnlyList<string> SafeFunctions =
    [
        "Length",
        "Concat",
        "Contains",
        "StartsWith",
        "EndsWith",
        "ToUpper",
        "ToLower",
        "Trim",
        "Count",
        "Sum",
        "Min",
        "Max",
        "IsNullOrEmpty",
        "Coalesce",
    ];

    /// <summary>
    /// The names an expression may not carry, whatever the expression does with them.
    /// </summary>
    private static readonly IReadOnlyList<string> ForbiddenNames =
    [
        "Reflection",
        "GetType",
        "Type",
        "Assembly",
        "Activator",
        "File",
        "Directory",
        "FileStream",
        "Path",
        "Environment",
        "Process",
        "ProcessStartInfo",
        "Http",
        "HttpClient",
        "WebRequest",
        "Socket",
        "Database",
        "DbConnection",
        "SqlConnection",
        "NpgsqlConnection",
        "ServiceProvider",
        "Service",
        "Eval",
        "Execute",
        "Compile",
        "Invoke",
    ];

    /// <summary>
    /// The expression is one the engine may read.
    /// </summary>
    public static bool IsAllowed(string? expression) => RefusalOf(expression) is null;

    /// <summary>
    /// The sentence that says why the expression is not allowed, or null when it is.
    /// </summary>
    public static string? RefusalOf(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var text = expression;

        // A dot that is not between two digits is a path into a type or a namespace.
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] != '.')
            {
                continue;
            }

            var before = index > 0 ? text[index - 1] : ' ';
            var after = index + 1 < text.Length ? text[index + 1] : ' ';

            if (char.IsDigit(before) && char.IsDigit(after))
            {
                continue;
            }

            return "The expression reaches a type or a namespace, and it may not.";
        }

        var names = new List<string>();
        var indexOfName = 0;

        while (indexOfName < text.Length)
        {
            if (!char.IsLetter(text[indexOfName]) && text[indexOfName] != '_')
            {
                indexOfName++;
                continue;
            }

            var start = indexOfName;

            while (indexOfName < text.Length
                && (char.IsLetterOrDigit(text[indexOfName]) || text[indexOfName] == '_'))
            {
                indexOfName++;
            }

            names.Add(text[start..indexOfName]);
        }

        foreach (var name in names)
        {
            if (ForbiddenNames.Contains(name, StringComparer.Ordinal))
            {
                return $"The expression names '{name}', and it may not.";
            }
        }

        foreach (var called in CalledNames(text))
        {
            if (!SafeFunctions.Contains(called, StringComparer.Ordinal))
            {
                return
                    $"The expression calls '{called}', and only these functions may be called: " +
                    $"{string.Join(", ", SafeFunctions)}.";
            }
        }

        return null;
    }

    /// <summary>
    /// The names the expression calls: an identifier that is followed by a bracket.
    /// </summary>
    private static IReadOnlyList<string> CalledNames(string expression)
    {
        var called = new List<string>();
        var index = 0;

        while (index < expression.Length)
        {
            if (!char.IsLetter(expression[index]) && expression[index] != '_')
            {
                index++;
                continue;
            }

            var start = index;

            while (index < expression.Length
                && (char.IsLetterOrDigit(expression[index]) || expression[index] == '_'))
            {
                index++;
            }

            var name = expression[start..index];

            // The bracket that follows the name is what makes it a call.
            var after = index;

            while (after < expression.Length && char.IsWhiteSpace(expression[after]))
            {
                after++;
            }

            if (after < expression.Length && expression[after] == '(')
            {
                called.Add(name);
            }
        }

        return called;
    }
}
