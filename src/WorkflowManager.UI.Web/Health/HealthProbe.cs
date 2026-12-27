namespace WorkflowManager.UI.Web.Health;

/// <summary>
/// The probe of the container: it asks the portal whether it is ready to serve.
/// </summary>
/// <remarks>
/// The health check of an image has to ask the service over HTTP: a command that only
/// proves that the runtime starts says nothing about the service. The probe runs in a
/// process of its own, so it does not start the portal and it needs none of its secrets.
/// <para>
/// The shape of the probe is the one of the platform's own probe
/// (<c>WorkflowManager.Service.Api.Health.HealthProbe</c>): each host owns the probe of
/// its own container, and the two of them ask their own path.
/// </para>
/// </remarks>
public static class HealthProbe
{
    /// <summary>The argument that asks the process for the probe and not for the portal.</summary>
    public const string Argument = "--healthcheck";

    /// <summary>The path of the readiness of the portal.</summary>
    public const string ReadyPath = "/health";

    /// <summary>The address of the portal when nothing else is named.</summary>
    public const string DefaultAddress = "http://localhost:8080";

    /// <summary>Whether the process was asked for the probe and not for the portal.</summary>
    public static bool IsRequested(string[] args) =>
        args.Any(argument => string.Equals(argument, Argument, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Asks the portal whether it is ready. The answer of the probe is the exit code of
    /// the process.
    /// </summary>
    public static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        var address = AddressOf(args);

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        try
        {
            using var response = await client.GetAsync(address, cancellationToken);

            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (HttpRequestException failure)
        {
            // The portal is not answering: the container is not ready.
            Console.Error.WriteLine($"The portal did not answer at {address}: {failure.Message}");

            return 1;
        }
        catch (TaskCanceledException)
        {
            Console.Error.WriteLine($"The portal did not answer at {address} in time.");

            return 1;
        }
    }

    /// <summary>
    /// The address of the probe: the one that is named on the command line, or the one the
    /// portal listens on.
    /// </summary>
    /// <remarks>
    /// The address of the portal is written as <c>http://+:8080</c>, and the wildcard
    /// does not answer: the probe asks the host itself.
    /// </remarks>
    public static string AddressOf(string[] args)
    {
        var named = args.FirstOrDefault(argument =>
            !argument.StartsWith('-') && Uri.TryCreate(argument, UriKind.Absolute, out _));

        if (named is not null)
        {
            return named;
        }

        var configured = Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? DefaultAddress;

        var first = configured
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? DefaultAddress;

        return first.Replace("+", "localhost", StringComparison.Ordinal).TrimEnd('/') + ReadyPath;
    }
}
