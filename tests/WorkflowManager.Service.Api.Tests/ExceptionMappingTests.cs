using Microsoft.AspNetCore.Http;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Service.Api.Middleware;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The failures of the platform are answered with the shape the contracts define. The
/// refusal of a job of the platform is a fact about the request, so it is answered like
/// every other refusal of a request: a 400 that names the field that was wrong.
/// </summary>
public class ExceptionMappingTests
{
    [Fact]
    public void The_refusal_of_a_job_of_the_platform_is_answered_with_the_field_that_was_wrong()
    {
        var (statusCode, error) = ExceptionHandlingMiddleware.Map(
            new PlatformInternalJobException("outbox.dispatch", "tenant-1"),
            "corr-1");

        Assert.Equal(StatusCodes.Status400BadRequest, statusCode);
        Assert.Equal("ValidationFailed", error.Code);

        var detail = Assert.Single(error.Details!);

        Assert.Equal(PlatformInternalJobException.Field, detail.Field);
        Assert.Contains("outbox.dispatch", detail.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_that_carries_a_state_the_platform_does_not_know_is_answered_without_the_value()
    {
        var (statusCode, error) = ExceptionHandlingMiddleware.Map(
            new WorkflowDefinitionStatusException("a_state_nobody_knows"),
            "corr-1");

        Assert.Equal(StatusCodes.Status500InternalServerError, statusCode);
        Assert.Equal("InternalError", error.Code);

        // The value of the row is data of the platform: the caller reads a sentence that
        // says the row is broken, and the operator reads the value in the log.
        Assert.DoesNotContain("a_state_nobody_knows", error.Message!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_failure_nobody_expected_is_answered_with_the_error_of_the_platform()
    {
        var (statusCode, error) = ExceptionHandlingMiddleware.Map(
            new InvalidOperationException("a detail of the internals"),
            "corr-1");

        Assert.Equal(StatusCodes.Status500InternalServerError, statusCode);
        Assert.Equal("UnexpectedError", error.Code);

        // The message of the failure may carry a detail of the internals: it is never
        // given to the caller.
        Assert.DoesNotContain("internals", error.Message!, StringComparison.Ordinal);
    }
}
