using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;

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
/// its own container, the two of them ask their own path, and a test of the architecture
/// holds them to the same reading of an address.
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

    /// <summary>The most the probe reads of the body of an answer.</summary>
    public const int MaxBodyBytes = 64 * 1024;

    /// <summary>How long the probe waits for the whole answer, headers and body.</summary>
    public const int TimeoutSeconds = 5;

    /// <summary>Whether the process was asked for the probe and not for the portal.</summary>
    public static bool IsRequested(string[] args) =>
        args.Any(argument => string.Equals(argument, Argument, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Asks the portal whether it answers. The answer of the probe is the exit code of
    /// the process.
    /// </summary>
    /// <param name="args">The arguments of the process.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    /// <param name="error">
    /// Where the reasons of the probe are written. The container reads them on the error
    /// stream of the process, and a test reads them on a stream of its own - so the
    /// reason of the probe never depends on a stream that is global to the process.
    /// </param>
    /// <param name="configuredUrls">
    /// The addresses the portal listens on, when they are known. The environment of the
    /// process is read when nothing is given.
    /// </param>
    public static async Task<int> RunAsync(
        string[] args,
        CancellationToken cancellationToken,
        TextWriter? error = null,
        string? configuredUrls = null)
    {
        var reason = error ?? Console.Error;

        string? address = null;

        // The whole answer has one budget: the headers and the body. A budget that ends
        // with the headers would leave the body of a stranger unbounded in time, and a
        // listener that writes the headers and then says nothing would keep the probe
        // alive for ever - and the image would kill it without a reason in its log.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        budget.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));

        // The probe asks the portal it was told to ask: a redirect is not followed, for
        // the answer of a stranger is not the answer of the portal either. The body is
        // read by the probe itself and not by the client, so that a foreign listener on
        // the port of the container cannot make the probe allocate.
        using var client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = AcceptLoopbackCertificate,
        })
        {
            // The budget of the probe is the clock of the answer, and not the one of the
            // client: the clock of the client ends with the headers.
            Timeout = Timeout.InfiniteTimeSpan,
        };

        try
        {
            address = AddressOf(args, configuredUrls);

            using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, budget.Token);

            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;

                // A redirect is not the answer of the portal: the probe follows none, and
                // the reason says where the answer pointed - the size of the place and
                // not the place itself, for the answer of a stranger is not written to the
                // log of the container.
                if (status is >= 300 and <= 399)
                {
                    var place = response.Headers.Location?.ToString();

                    reason.WriteLine(
                        $"The portal answered {address} with a redirect to a place of {place?.Length ?? 0} characters ({status}). The probe follows no redirect.");

                    return 1;
                }

                reason.WriteLine($"The portal answered {address} with {status}.");

                return 1;
            }

            // The body of an answer that is bigger than the probe reads is refused before
            // it is read: the size of a stranger's body is not read, and the body itself
            // is never written to the log of the container.
            var length = response.Content.Headers.ContentLength;

            if (length is not null && length > MaxBodyBytes)
            {
                reason.WriteLine(
                    $"The portal answered {address} with a body of {length} bytes, more than the probe reads.");

                return 1;
            }

            var (read, answer) = await ReadBodyAsync(response, budget.Token);

            if (read > MaxBodyBytes)
            {
                reason.WriteLine(
                    $"The portal answered {address} with a body of more than {MaxBodyBytes} bytes, more than the probe reads.");

                return 1;
            }

            // The answer of the portal is read as well: a foreign listener on the port of
            // the container answers 200 as well, and it is not the portal. The body of a
            // stranger is not written to the log of the container - only its size is.
            // The mark of the byte order is not part of the answer.
            var trimmed = answer.Trim().TrimStart('\uFEFF').Trim();

            if (!string.Equals(trimmed, HealthyAnswer, StringComparison.OrdinalIgnoreCase))
            {
                reason.WriteLine(
                    $"The portal answered {address} with a body of {trimmed.Length} characters and not with '{HealthyAnswer}'.");

                return 1;
            }

            return 0;
        }
        catch (HttpRequestException failure)
        {
            // The portal is not answering: the container is not alive.
            reason.WriteLine($"The portal did not answer at {Where()}: {failure.Message}");

            return 1;
        }
        catch (OperationCanceledException)
        {
            // The caller of the probe is gone, or the budget of the answer ran out: the
            // two are told apart, for the reason of the second one is the one that the
            // image of the container waits for.
            if (cancellationToken.IsCancellationRequested)
            {
                reason.WriteLine($"The caller of the probe stopped waiting at {Where()}.");

                return 1;
            }

            reason.WriteLine($"The portal did not answer at {Where()} in time.");

            return 1;
        }
        catch (InvalidOperationException failure)
        {
            // The address of the portal is not one that can be asked: the answer of the
            // probe is the exit code, and an address that cannot be read is a failure.
            reason.WriteLine($"The address of the portal cannot be asked at {Where()}: {failure.Message}");

            return 1;
        }
        catch (UriFormatException failure)
        {
            reason.WriteLine($"The address of the portal cannot be read at {Where()}: {failure.Message}");

            return 1;
        }
        catch (NotSupportedException failure)
        {
            // The address of the portal is one that the client cannot ask at all: the
            // answer of the probe is the exit code, and that is a failure as well.
            reason.WriteLine($"The address of the portal cannot be asked at {Where()}: {failure.Message}");

            return 1;
        }

        // The address of the portal, or the name of the place where it should have been.
        string Where() => address ?? "the address of the portal";
    }

    /// <summary>
    /// The certificate of the host itself: the probe asks the host of the container, and
    /// the trust of the image is not the trust of the host.
    /// </summary>
    /// <remarks>
    /// The probe asks the host itself, so the answer travels over the loopback of the
    /// machine and not over a network: a certificate of the host that the image does not
    /// trust is not a stranger's certificate, it is the certificate of the portal the
    /// probe was told to ask. A name that is not the host itself is refused as the
    /// client refuses it.
    /// </remarks>
    private static bool AcceptLoopbackCertificate(
        HttpRequestMessage request,
        X509Certificate2? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None)
        {
            return true;
        }

        var host = request.RequestUri?.Host;

        if (string.IsNullOrEmpty(host))
        {
            return false;
        }

        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }

    /// <summary>
    /// The body of the answer, read by the probe and not by the client.
    /// </summary>
    /// <remarks>
    /// The answer of a health check is a word, and the probe reads a little more than
    /// that: a foreign listener on the port of the container must not be able to make
    /// the probe allocate. The probe reads one byte more than it accepts, so that a body
    /// that is too big is known to be too big.
    /// </remarks>
    private static async Task<(int Read, string Answer)> ReadBodyAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);

        var buffer = new byte[MaxBodyBytes + 1];
        var read = 0;

        while (read < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(read, buffer.Length - read), cancellationToken);

            if (count == 0)
            {
                break;
            }

            read += count;
        }

        return (read, Encoding.UTF8.GetString(buffer, 0, read));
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
    /// <para>
    /// A named address that the probe cannot ask is refused and not dropped: the probe
    /// asks the portal it was told to ask, or it says why it cannot.
    /// </para>
    /// </remarks>
    /// <param name="args">The arguments of the process.</param>
    /// <param name="configuredUrls">
    /// The addresses the portal listens on, when they are known. The environment of the
    /// process is read when nothing is given.
    /// </param>
    public static string AddressOf(string[] args, string? configuredUrls = null)
    {
        var named = args
            .Where(argument => !argument.StartsWith('-'))
            .SelectMany(argument => argument.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(argument => argument.Length > 0)
            .ToList();

        var asked = named.FirstOrDefault(LooksLikeAnAddress);

        if (asked is not null)
        {
            return Normalize(asked);
        }

        // An address of another scheme is not one the probe can ask, and it is not
        // dropped in favour of another address: the caller is told why.
        var refused = named.FirstOrDefault(LooksLikeAnAddressOfAnotherScheme);

        if (refused is not null)
        {
            throw new NotSupportedException(RefusalOf(refused));
        }

        var configured = configuredUrls
            ?? ConfiguredUrls()
            ?? PortsOf(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS"), "ASPNETCORE_HTTP_PORTS")
            ?? PortsOf(Environment.GetEnvironmentVariable("ASPNETCORE_HTTPS_PORTS"), "ASPNETCORE_HTTPS_PORTS", secure: true)
            ?? DefaultAddress;

        var first = configured
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? DefaultAddress;

        return Normalize(first);
    }

    /// <summary>
    /// Whether the argument names an address at all.
    /// </summary>
    /// <remarks>
    /// The wildcard of the container (<c>http://+:8080</c>) is not an address that
    /// <see cref="Uri"/> reads, and it is one all the same - so the name is read in parts
    /// and not through <see cref="Uri"/>. Only an address of the web is one: a file or a
    /// pipe is not a thing the probe can ask.
    /// </remarks>
    private static bool LooksLikeAnAddress(string argument)
    {
        var schemeEnd = argument.IndexOf("://", StringComparison.Ordinal);

        if (schemeEnd <= 0)
        {
            return false;
        }

        var scheme = argument[..schemeEnd];

        if (!scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
            && !scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var authority = argument[(schemeEnd + 3)..];

        var authorityEnd = authority.IndexOfAny(['/', '?', '#']);

        if (authorityEnd >= 0)
        {
            authority = authority[..authorityEnd];
        }

        return authority.Length > 0;
    }

    /// <summary>
    /// Whether the argument names an address of a scheme that the probe cannot ask.
    /// </summary>
    private static bool LooksLikeAnAddressOfAnotherScheme(string argument) =>
        argument.Contains("://", StringComparison.Ordinal) && !LooksLikeAnAddress(argument);

    /// <summary>
    /// The reason why an address is refused: an address of another scheme is not one the
    /// probe can ask, and an address of the web that names no host cannot be read.
    /// </summary>
    private static string RefusalOf(string address)
    {
        var schemeEnd = address.IndexOf("://", StringComparison.Ordinal);

        var scheme = schemeEnd > 0 ? address[..schemeEnd] : string.Empty;

        var isOfTheWeb = scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
            || scheme.Equals("https", StringComparison.OrdinalIgnoreCase);

        return isOfTheWeb
            ? $"The address '{address}' names no host and cannot be read."
            : $"The address '{address}' is not one the probe can ask.";
    }

    /// <summary>
    /// The addresses the portal listens on, when the environment names them.
    /// </summary>
    /// <remarks>
    /// An empty variable is no variable: the host treats it as unset, and the probe has
    /// to treat it the same way - a probe that reads an empty value as an address would
    /// ask the default address of a portal that listens somewhere else. A variable that
    /// holds nothing but spaces is a mistake of the deployment, and the host refuses to
    /// start on it - so the probe refuses it as well, and it does not drop it in favour
    /// of the ports.
    /// </remarks>
    private static string? ConfiguredUrls()
    {
        var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");

        if (string.IsNullOrEmpty(urls))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(urls))
        {
            throw new NotSupportedException(
                "The addresses of ASPNETCORE_URLS are blank and name no address the probe can ask.");
        }

        return urls;
    }

    /// <summary>
    /// The address of the portal when the deployment names its ports and not its
    /// addresses.
    /// </summary>
    /// <remarks>
    /// A deployment may name the ports the portal listens on
    /// (<c>ASPNETCORE_HTTP_PORTS</c> or <c>ASPNETCORE_HTTPS_PORTS</c>) instead of the
    /// addresses (<c>ASPNETCORE_URLS</c>). The ports are a list separated by a
    /// semicolon, and the probe asks the host itself on the first of them. A value the
    /// host would refuse is refused by the probe as well, and it is not dropped in
    /// favour of another address.
    /// </remarks>
    private static string? PortsOf(string? ports, string variable, bool secure = false)
    {
        if (string.IsNullOrWhiteSpace(ports))
        {
            return null;
        }

        var named = ports
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (named.Count == 0)
        {
            return null;
        }

        var numbers = new List<int>(named.Count);

        foreach (var port in named)
        {
            // The number is read once and in the same way every time: a port that is read
            // twice can be read twice differently.
            if (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || number <= 0
                || number > 65535)
            {
                throw new NotSupportedException($"The ports '{ports}' of {variable} name no port the probe can ask.");
            }

            numbers.Add(number);
        }

        return $"{(secure ? "https" : "http")}://localhost:{numbers[0]}";
    }

    /// <summary>
    /// The address as the probe asks it: the wildcard of the container is the host
    /// itself, and a named address that carries no path is asked for the path of the
    /// probe.
    /// </summary>
    /// <remarks>
    /// Only the host of the address is rewritten: a <c>+</c> is a legal character of a
    /// path and of a query, and a path that carries one is not a wildcard. The name of a
    /// user is not a part of the host either, so it is carried over untouched.
    /// </remarks>
    private static string Normalize(string address)
    {
        var trimmed = address.Trim();

        var schemeEnd = trimmed.IndexOf("://", StringComparison.Ordinal);

        if (schemeEnd < 0)
        {
            // The address cannot be read: the caller of the probe sees the failure in the
            // exit code of the process.
            return trimmed;
        }

        var scheme = trimmed[..schemeEnd];

        var authorityStart = schemeEnd + 3;

        var authorityEnd = trimmed.IndexOfAny(['/', '?', '#'], authorityStart);

        if (authorityEnd < 0)
        {
            authorityEnd = trimmed.Length;
        }

        var authority = trimmed[authorityStart..authorityEnd];
        var rest = trimmed[authorityEnd..];

        // The query and the fragment are split off first: a slash at the end of a query is
        // not a slash of the path.
        var query = string.Empty;
        var queryStart = rest.IndexOfAny(['?', '#']);

        if (queryStart >= 0)
        {
            query = rest[queryStart..];
            rest = rest[..queryStart];
        }

        // The path of the probe when the address names none. The slashes at the end of
        // the path are trimmed first: an address that names nothing but slashes names no
        // path.
        rest = rest.TrimEnd('/');

        if (rest.Length == 0)
        {
            rest = HealthPath;
        }

        // The name of a user is not a part of the host: it is carried over as it is.
        var user = string.Empty;
        var at = authority.LastIndexOf('@');

        if (at >= 0)
        {
            user = authority[..(at + 1)];
            authority = authority[(at + 1)..];
        }

        var host = authority;
        var port = string.Empty;

        if (authority.StartsWith('['))
        {
            // An address of an IPv6 literal: the host is the part in the brackets, and
            // the port is what follows them.
            var closing = authority.IndexOf(']');

            if (closing >= 0)
            {
                host = authority[..(closing + 1)];
                port = authority[(closing + 1)..];
            }
        }
        else
        {
            var colon = authority.IndexOf(':');

            // One colon is a host and a port; several of them are an address of an IPv6
            // literal that is not in brackets, and the whole of it is the host.
            if (colon >= 0 && colon == authority.LastIndexOf(':'))
            {
                host = authority[..colon];
                port = authority[colon..];
            }
        }

        host = host switch
        {
            "+" or "*" or "0.0.0.0" or "::" or "[::]" => "localhost",
            _ => host,
        };

        return $"{scheme}://{user}{host}{port}{rest}{query}";
    }
}
