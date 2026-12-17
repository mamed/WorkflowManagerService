using System.Net;

namespace WorkflowManager.Client.Contracts.Common;

/// <summary>
/// Thrown when the service answers with a failure. The body of the failure is on the
/// exception, so a caller can tell a denied request from a broken one.
/// </summary>
public sealed class ApiException : Exception
{
    public ApiException(HttpStatusCode statusCode, ApiError error)
        : base(error.Message)
    {
        StatusCode = statusCode;
        Error = error;
    }

    public HttpStatusCode StatusCode { get; }

    public ApiError Error { get; }
}
