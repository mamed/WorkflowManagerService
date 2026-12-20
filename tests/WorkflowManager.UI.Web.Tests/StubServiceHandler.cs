using System.Net;
using System.Text;

namespace WorkflowManager.UI.Web.Tests;

/// <summary>
/// A stub of the service: it answers every call with a fixed body and remembers what it
/// was asked.
/// </summary>
public sealed class StubServiceHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string> _answer;
    private readonly Func<HttpRequestMessage, HttpStatusCode>? _status;

    /// <summary>
    /// A stub of the service: it answers every call with a fixed body and remembers what
    /// it was asked. A test may answer a call with a failure, and the status of the
    /// answer is then its own.
    /// </summary>
    public StubServiceHandler(
        Func<HttpRequestMessage, string> answer,
        Func<HttpRequestMessage, HttpStatusCode>? status = null)
    {
        _answer = answer;
        _status = status;
    }

    /// <summary>The requests the console made.</summary>
    public List<(string Method, string Path, string Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken);

        Requests.Add((request.Method.Method, request.RequestUri?.AbsolutePath ?? string.Empty, body));

        var statusCode = _status?.Invoke(request) ?? HttpStatusCode.OK;

        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(_answer(request), Encoding.UTF8, "application/json"),
        };
    }
}
