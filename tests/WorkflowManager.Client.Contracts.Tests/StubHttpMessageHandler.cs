using System.Net;
using System.Text;

namespace WorkflowManager.Client.Contracts.Tests;

/// <summary>
/// A transport that answers with a canned response and records what it was asked.
/// </summary>
public sealed class StubHttpMessageHandler(
    HttpStatusCode statusCode,
    string? body,
    string contentType = "application/json")
    : HttpMessageHandler
{
    public HttpRequestMessage? Request { get; private set; }

    public string? RequestBody { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Request = request;

        if (request.Content is not null)
        {
            RequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
        }

        var response = new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(body ?? string.Empty, Encoding.UTF8, contentType),
        };

        return response;
    }
}
