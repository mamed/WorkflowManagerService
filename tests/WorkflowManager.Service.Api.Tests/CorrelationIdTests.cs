using Microsoft.AspNetCore.Http;
using WorkflowManager.Application.Requests;
using WorkflowManager.Service.Api.Hosting;
using WorkflowManager.Service.Api.Middleware;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// The correlation id of a request ends up in a log line and in a column of a row, so a
/// caller cannot put anything in it that does not belong there.
/// </summary>
public class CorrelationIdTests
{
    [Fact]
    public async Task The_correlation_id_the_caller_sent_is_kept()
    {
        var correlation = await CorrelationOfAsync("corr-42");

        Assert.Equal("corr-42", correlation.CorrelationId);
    }

    [Fact]
    public async Task A_correlation_id_that_holds_the_shape_of_the_specification_is_kept()
    {
        // The shape of §5: alphanumerics and the characters . _ : @ -.
        var correlation = await CorrelationOfAsync("corr.id_1:2@3-4");

        Assert.Equal("corr.id_1:2@3-4", correlation.CorrelationId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("corr\n42")]
    [InlineData("corr\u000042")]
    [InlineData("corr 42")]
    [InlineData("corr/42")]
    [InlineData("corr#42")]
    [InlineData("corr=42")]
    public async Task A_correlation_id_that_cannot_be_carried_is_refused(string sent)
    {
        var correlation = await CorrelationOfAsync(sent);

        // The request keeps the id of its trace: the one the caller sent is not carried.
        Assert.NotEqual(sent, correlation.CorrelationId);
        Assert.NotEmpty(correlation.CorrelationId);
    }

    [Fact]
    public async Task A_correlation_id_that_is_too_long_is_refused()
    {
        var correlation = await CorrelationOfAsync(new string('c', 500));

        Assert.NotEqual(500, correlation.CorrelationId.Length);
        Assert.NotEmpty(correlation.CorrelationId);
    }

    private static async Task<CorrelationContext> CorrelationOfAsync(string sent)
    {
        var context = new DefaultHttpContext();
        context.TraceIdentifier = "trace-1";
        context.Request.Headers[CorrelationContext.HeaderName] = sent;

        var correlation = new CorrelationContext();
        var actor = new ActorContext();

        var middleware = new ActorContextMiddleware(_ => Task.CompletedTask);
        await middleware.InvokeAsync(context, actor, correlation);

        return correlation;
    }
}
