using System.Globalization;
using WorkflowManager.Application.Requests;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The precondition of a change of the administration: the version of the record the
/// caller changes.
/// </summary>
/// <remarks>
/// The version travels in the standard <c>If-Match</c> header, and the answer carries it
/// in the standard <c>ETag</c> header: the shape of the contract of the CMS carries no
/// version of its own, so the header is the place of the version.
/// <para>
/// A change without the header is refused with a <c>400</c>: the caller has to say which
/// version it changes. A change with a version that is not the one of the record is
/// refused with a <c>412</c>, and it changes no row.
/// </para>
/// </remarks>
public static class AdminPreconditions
{
    /// <summary>The header that carries the version of the record the caller changes.</summary>
    public const string HeaderName = "If-Match";

    /// <summary>
    /// The version the caller sent.
    /// </summary>
    /// <param name="request">The request of the caller.</param>
    public static int ExpectedVersion(HttpRequest request)
    {
        var sent = request.Headers[HeaderName].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(sent))
        {
            throw new ValidationException(
            [
                new ValidationFailure(HeaderName, "The version of the record is required in the If-Match header."),
            ]);
        }

        // The header may carry the version as a quoted tag: the quotes are not part of
        // the version.
        var text = sent.Trim().Trim('"');

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var version))
        {
            throw new ValidationException(
            [
                new ValidationFailure(HeaderName, "The If-Match header carries the version of the record."),
            ]);
        }

        return version;
    }
}
