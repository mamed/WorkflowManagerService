using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Service.Api.Hosting;
using WorkflowManager.Service.Api.Middleware;

namespace WorkflowManager.Service.Api.Tests;

/// <summary>
/// A request that fails is answered with the shape of the contracts, and the answer says
/// what the caller may know about it.
/// </summary>
public class ExceptionHandlingTests
{
    [Fact]
    public async Task A_resource_that_is_not_there_is_answered_with_a_not_found()
    {
        var response = await CallAsync(new ResourceNotFoundException("Workflow instance w-1 does not exist."));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var error = await ErrorOfAsync(response);

        Assert.Equal("NotFound", error.Code);
        Assert.Contains("does not exist", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_state_that_forbids_the_request_is_answered_with_a_conflict()
    {
        var response = await CallAsync(new DomainConflictException("The workflow has ended and cannot be resumed."));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var error = await ErrorOfAsync(response);

        Assert.Equal("Conflict", error.Code);
        Assert.Contains("cannot be resumed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_transition_that_the_state_machine_forbids_is_answered_with_a_conflict()
    {
        var response = await CallAsync(new WorkflowTransitionException("A workflow that has ended cannot be completed."));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var error = await ErrorOfAsync(response);

        Assert.Equal("Conflict", error.Code);
    }

    [Fact]
    public async Task A_write_that_lost_the_race_is_answered_with_a_conflict()
    {
        var response = await CallAsync(new WorkflowConcurrencyException("The workflow was changed by another request."));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task A_permission_that_is_not_given_is_answered_with_a_forbidden()
    {
        var response = await CallAsync(new AuthorizationDeniedException("Workflow.Instance.Start", "WorkflowInstance", "w-1"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var error = await ErrorOfAsync(response);

        Assert.Equal("PermissionDenied", error.Code);
    }

    [Fact]
    public async Task A_request_that_is_not_valid_is_answered_with_a_bad_request()
    {
        var response = await CallAsync(new ValidationException([new ValidationFailure("name", "The name is required.")]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = await ErrorOfAsync(response);

        Assert.Equal("ValidationFailed", error.Code);
    }

    [Fact]
    public async Task A_failure_nobody_expected_is_answered_with_a_generic_error()
    {
        var response = await CallAsync(
            new InvalidOperationException("The column 'TenantId' of the table 'workflow_mgr' does not exist."));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        var error = await ErrorOfAsync(response);

        Assert.Equal("UnexpectedError", error.Code);
        Assert.Equal("The request could not be completed.", error.Message);
    }

    [Fact]
    public async Task A_failure_nobody_expected_does_not_carry_its_message_to_the_caller()
    {
        var response = await CallAsync(
            new InvalidOperationException("The column 'TenantId' of the table 'workflow_mgr' does not exist."));

        var body = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("workflow_mgr", body, StringComparison.Ordinal);
        Assert.DoesNotContain("TenantId", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failure_after_the_answer_has_begun_is_not_answered_twice()
    {
        await using var app = Build(async context =>
        {
            await context.Response.WriteAsync("partial");
            await context.Response.Body.FlushAsync();

            throw new InvalidOperationException("the internals of the platform");
        });

        await app.StartAsync();

        using var client = app.GetTestClient();

        // The answer has begun: the middleware may not write a second body, and the
        // failure is left to the host. Without the guard, the failure of the second write
        // would hide the one that really happened.
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => client.GetAsync("/probe"));

        var original = OriginalOf(failure);

        Assert.NotNull(original);
        Assert.Contains("the internals of the platform", original.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The failure that really happened, wherever it sits in the chain of the failures.
    /// </summary>
    private static InvalidOperationException? OriginalOf(Exception failure)
    {
        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current is InvalidOperationException invalid
                && invalid.Message.Contains("the internals of the platform", StringComparison.Ordinal))
            {
                return invalid;
            }
        }

        return null;
    }

    /// <summary>
    /// The host of the middleware, with nothing else in it.
    /// </summary>
    private static WebApplication Build(RequestDelegate handler)
    {
        var builder = WebApplication.CreateBuilder();

        builder.WebHost.UseTestServer();

        builder.Services.AddLogging();
        builder.Services.AddScoped<CorrelationContext>();

        var app = builder.Build();

        app.UseMiddleware<ExceptionHandlingMiddleware>();
        app.Run(handler);

        return app;
    }

    private static async Task<HttpResponseMessage> CallAsync(Exception failure)
    {
        await using var app = Build(_ => throw failure);

        await app.StartAsync();

        using var client = app.GetTestClient();

        return await client.GetAsync("/probe");
    }

    private static async Task<ApiError> ErrorOfAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();

        return JsonSerializer.Deserialize<ApiError>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The answer of the request carries no error.");
    }
}
