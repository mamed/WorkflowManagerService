namespace WorkflowManager.UI.Web.Health;

/// <summary>
/// The probe of the container: it asks the portal over HTTP whether it answers.
/// </summary>
/// <remarks>
/// The health check of an image has to ask the service over HTTP: a command that only
/// proves that the runtime starts says nothing about the service. The probe runs in a
/// process of its own, so it does not start the portal and it needs none of its secrets.
/// <para>
/// The probe asks a liveness question and not a readiness one: it proves that the portal
/// answers, and not that the portal reaches the platform it talks to. A container that
/// answers is alive; whether it can serve is the question of the deployment.
/// </para>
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

    /// <summary>The path the portal answers when it is alive.</summary>
    public const string HealthPath = "/health";

    /// <summary>The answer the portal gives on that path when it is alive.</summary>
    public const string HealthyAnswer = "Healthy";

    /// <summary>The address of the portal when nothing else is named.</summary>
    public const string DefaultAddress = "http://localhost:8080";

    /// <summary>Whether the process was asked for the probe and not for the portal.</summary>
    public static bool IsRequested(string[] args) =>
        args.Any(argument => string.Equals(argument, Argument, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Asks the portal whether it answers. The answer of the probe is the exit code of
    /// the process.
    /// </summary>
    public static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        var address = AddressOf(args);

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        try
        {
            using var response = await client.GetAsync(address, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                Console.Error.WriteLine($"The portal answered {address} with {(int)response.StatusCode}.");

                return 1;
            }

            // The answer of the portal is read as well: a foreign listener on the port of
            // the container answers 200 as well, and it is not the portal.
            var answer = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();

            if (!string.Equals(answer, HealthyAnswer, StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"The portal answered {address} with '{answer}' and not with '{HealthyAnswer}'.");

                return 1;
            }

            return 0;
        }
        catch (HttpRequestException failure)
        {
            // The portal is not answering: the container is not alive.
            Console.Error.WriteLine($"The portal did not answer at {address}: {failure.Message}");

            return 1;
        }
        catch (TaskCanceledException)
        {
            Console.Error.WriteLine($"The portal did not answer at {address} in time.");

            return 1;
        }
        catch (InvalidOperationException failure)
        {
            // The address of the portal is not one that can be asked: the answer of the
            // probe is the exit code, and an address that cannot be read is a failure.
            Console.Error.WriteLine($"The address of the portal cannot be asked at {address}: {failure.Message}");

            return 1;
        }
        catch (UriFormatException failure)
        {
            Console.Error.WriteLine($"The address of the portal cannot be read at {address}: {failure.Message}");

            return 1;
        }
    }

    /// <summary>
    /// The address of the probe: the one that is named on the command line, or the one the
    /// portal listens on.
    /// </summary>
    /// <remarks>
    /// The address of the portal is written as <c>http://+:8080</c>, and the wildcard
    /// does not answer: the probe asks the host itself. A named address that carries no
    /// path is asked for the path of the probe, so that a caller that names the portal
    /// does not have to name its path as well.
    /// </remarks>
    /// <param name="args">The arguments of the process.</param>
    /// <param name="configuredUrls">
    /// The addresses the portal listens on, when they are known. The environment of the
    /// process is read when nothing is given.
    /// </param>
    public static string AddressOf(string[] args, string? configuredUrls = null)
    {
        var named = args.FirstOrDefault(argument =>
            !argument.StartsWith('-') && Uri.TryCreate(argument, UriKind.Absolute, out _));

        if (named is not null)
        {
            return Normalize(named);
        }

        var configured = configuredUrls
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_URLS")
            ?? DefaultAddress;

        var first = configured
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? DefaultAddress;

        return Normalize(first);
    }

    /// <summary>
    /// The address as the probe asks it: the wildcard of the container is the host
    /// itself, and a named address that carries no path is asked for the path of the
    /// probe.
    /// </summary>
    private static string Normalize(string address)
    {
        var rewritten = address.Replace("+", "localhost", StringComparison.Ordinal).TrimEnd('/');

        if (!Uri.TryCreate(rewritten, UriKind.Absolute, out var uri))
        {
            // The address cannot be read: the caller of the probe sees the failure in the
            // exit code of the process.
            return rewritten;
        }

        var path = string.IsNullOrEmpty(uri.AbsolutePath) || uri.AbsolutePath == "/"
            ? HealthPath
            : uri.AbsolutePath;

        return new UriBuilder(uri) { Path = path }.Uri.AbsoluteUri;
    }
}
