using System.Text.Json;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Service.Api.Hosting;

namespace WorkflowManager.Service.Api.Middleware;

/// <summary>
/// Turns an exception into the error body the contracts define, so a client reads the same
/// shape whatever went wrong.
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context, CorrelationContext correlation)
    {
        try
        {
            await next(context);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            var (statusCode, error) = Map(failure, correlation.CorrelationId);

            if (statusCode >= 500)
            {
                logger.LogError(failure, "The request failed with {StatusCode}.", statusCode);
            }
            else
            {
                logger.LogWarning("{FailureType}: {Message}", failure.GetType().Name, failure.Message);
            }

            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json";

            await context.Response.WriteAsync(
                JsonSerializer.Serialize(error, SerializerOptions),
                cancellationToken: context.RequestAborted);
        }
    }

    private static (int StatusCode, ApiError Error) Map(Exception failure, string correlationId)
    {
        switch (failure)
        {
            case AuthorizationDeniedException denied:
                return (StatusCodes.Status403Forbidden, new ApiError
                {
                    Code = "PermissionDenied",
                    Message = denied.Message,
                    CorrelationId = correlationId,
                });

            case ValidationException validation:
                return (StatusCodes.Status400BadRequest, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = validation.Message,
                    CorrelationId = correlationId,
                    Details = validation.Failures
                        .Select(failure => new ApiErrorDetail(failure.Field, failure.Message))
                        .ToArray(),
                });

            case WorkflowDefinitionPayloadException payload:
                // The definition carries a payload the engine cannot read: the definition is
                // the problem, not the request that tried to run it.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "UnreadableDefinitionPayload",
                    Message = payload.Message,
                    CorrelationId = correlationId,
                });

            case InvalidOperationException invalid:
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "Conflict",
                    Message = invalid.Message,
                    CorrelationId = correlationId,
                });

            case KeyNotFoundException notFound:
                return (StatusCodes.Status404NotFound, new ApiError
                {
                    Code = "NotFound",
                    Message = notFound.Message,
                    CorrelationId = correlationId,
                });

            case UnauthorizedAccessException unauthorized:
                // The token is valid but does not say who the caller is: the request
                // cannot be served for it.
                return (StatusCodes.Status401Unauthorized, new ApiError
                {
                    Code = "Unauthorized",
                    Message = unauthorized.Message,
                    CorrelationId = correlationId,
                });

            default:
                return (StatusCodes.Status500InternalServerError, new ApiError
                {
                    Code = "UnexpectedError",
                    Message = "The request could not be completed.",
                    CorrelationId = correlationId,
                });
        }
    }
}
