using System.Text.Json;
using WorkflowManager.Application.Requests;
using WorkflowManager.Client.Contracts.Common;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.GraphSpecs;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.Preconditions;
using WorkflowManager.Core.Tasks;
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
            if (context.Response.HasStarted)
            {
                // The answer has begun: the body cannot be replaced, and a second write
                // would fail with an error of its own. The failure is left to the host,
                // which closes the connection.
                throw;
            }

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

    /// <summary>
    /// The answer of the request that failed.
    /// </summary>
    /// <remarks>
    /// Only the exceptions the platform raises on purpose say what went wrong. An
    /// <see cref="InvalidOperationException"/> that nobody expected is a failure of the
    /// platform and not a fact about the request, so its message - which may carry a
    /// detail of the internals - is never given to the caller.
    /// </remarks>
    internal static (int StatusCode, ApiError Error) Map(Exception failure, string correlationId)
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

            case RuleRefusedException refused:
                // The request was refused by a rule of the domain - the routing of an
                // item, the links between two items - and not by a payload that cannot
                // be read.
                return (StatusCodes.Status422UnprocessableEntity, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = refused.Message,
                    CorrelationId = correlationId,
                    Details = [new ApiErrorDetail(refused.Field, refused.Message)],
                });

            case PlatformInternalJobException platformJob:
                // The job of the platform belongs to the host: the tenant that asked for
                // it may not schedule it. The refusal names the field that was wrong,
                // like every other refusal of a request.
                return (StatusCodes.Status400BadRequest, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = platformJob.Message,
                    CorrelationId = correlationId,
                    Details = [new ApiErrorDetail(PlatformInternalJobException.Field, platformJob.Message)],
                });

            case WorkflowDefinitionStatusException:
                // The row carries a state the platform does not know: the row is broken,
                // and the operator reads which state it carries in the log of the
                // failure. The caller reads a sentence that says the row is broken and
                // not the value of the row: the value is data of the platform, and the
                // answer of a caller says nothing about the inside of the store.
                return (StatusCodes.Status500InternalServerError, new ApiError
                {
                    Code = "InternalError",
                    Message = "A workflow definition of the platform is in a state that the platform does not know.",
                    CorrelationId = correlationId,
                });

            case WorkflowContentChangedException moved:
                // The content of the definition moved between the moment the caller read
                // it and the moment the caller wrote it: the caller holds a draft that
                // is not there any more.
                return (StatusCodes.Status412PreconditionFailed, new ApiError
                {
                    Code = "ETagMismatch",
                    Message = moved.Message,
                    CorrelationId = correlationId,
                });

            case WorkflowActivityNotAllowedException activity:
                // The definition carries an activity the catalogue of the frozen baseline
                // does not hold (§2.1): the payload was read, and the definition is
                // refused.
                return (StatusCodes.Status422UnprocessableEntity, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = activity.Message,
                    CorrelationId = correlationId,
                    Details = [new ApiErrorDetail($"activities[{activity.Index}]", activity.Reason)],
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

            case ResourceNotFoundException notFound:
                // The resource the request names is not there.
                return (StatusCodes.Status404NotFound, new ApiError
                {
                    Code = "NotFound",
                    Message = notFound.Message,
                    CorrelationId = correlationId,
                });

            case TaskAlreadyClaimedException claimed:
                // The task is held by another officer: the refusal is a conflict, and the
                // code of it is its own, so the caller of the platform learns that the
                // task is taken and not merely that the request failed.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "TaskAlreadyClaimed",
                    Message = claimed.Message,
                    CorrelationId = correlationId,
                });

            case ApprovalQuorumNotMetException quorum:
                // The stage before the one the caller wants to decide did not collect the
                // approvals it needs. The code of it is its own.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "ApprovalQuorumNotMet",
                    Message = quorum.Message,
                    CorrelationId = correlationId,
                });

            case TaskContextRefusedException refusedContext:
                // The context of a step names something the platform does not accept: the
                // payload of the request is refused, and not the service that read it.
                return (StatusCodes.Status422UnprocessableEntity, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = refusedContext.Message,
                    CorrelationId = correlationId,
                });

            case ApprovalStageRefusedException refusedStage:
                // The stage of an approval is refused by the rule of the stages.
                return (StatusCodes.Status422UnprocessableEntity, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = refusedStage.Message,
                    CorrelationId = correlationId,
                });

            case TaskAwaitingApprovalException awaiting:
                // The task waits for the approval of its stage: the work is not over
                // while the approval of it is not given. The code of it is its own.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "TaskAwaitingApproval",
                    Message = awaiting.Message,
                    CorrelationId = correlationId,
                });

            case TaskClosedException closed:
                // The task is over, and nothing more will happen to it: the payload was
                // fine, and the state of the task is what says no. The refusal is a
                // conflict, and the contract of the CMS declares a conflict for these
                // routes.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "TaskClosed",
                    Message = closed.Message,
                    CorrelationId = correlationId,
                });

            case TaskApprovalRefusedException refusedApproval:
                // The approval of the task was refused: the work of the task was not
                // approved, and the task is not completed.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "TaskApprovalRefused",
                    Message = refusedApproval.Message,
                    CorrelationId = correlationId,
                });

            case TaskNotHeldException notHeld:
                // The task is held by another officer, or by nobody: the payload was
                // fine, and the state of the task is what says no.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "TaskNotHeld",
                    Message = notHeld.Message,
                    CorrelationId = correlationId,
                });

            case TaskNotInQueueException notInQueue:
                // The task is not in the queue the caller asked for: the queue of the
                // officer and the queue of the team are two queues, and the refusal
                // says that the task is not there and not that it is somewhere else.
                return (StatusCodes.Status404NotFound, new ApiError
                {
                    Code = "NotFound",
                    Message = notInQueue.Message,
                    CorrelationId = correlationId,
                });

            case ApprovalStageClosedException closed:
                // The stage was decided already: a second decision would rewrite the
                // record of the first one.
                return (StatusCodes.Status422UnprocessableEntity, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = closed.Message,
                    CorrelationId = correlationId,
                });

            case ApprovalNotDecidedByCallerException notDecided:
                // The stage waits for another officer. The caller holds the permission of
                // the decision and may not decide **this** stage: the code of the
                // refusal is its own, and the answer of the boundary is the refusal of
                // the caller either way.
                return (StatusCodes.Status403Forbidden, new ApiError
                {
                    Code = "ApprovalNotDecidedByCaller",
                    Message = notDecided.Message,
                    CorrelationId = correlationId,
                });

            case DomainConflictException conflict:
                // The resource is there, but the state of it forbids what the request asks.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "Conflict",
                    Message = conflict.Message,
                    CorrelationId = correlationId,
                });

            case TemplateNotApprovedException notApproved:
                // The version that is rendered is not the version that may be rendered:
                // only the active version of an active template may be rendered (D17).
                // The code of it is the one of the group of the templates.
                return (StatusCodes.Status422UnprocessableEntity, new ApiError
                {
                    Code = "TemplateNotApproved",
                    Message = notApproved.Message,
                    CorrelationId = correlationId,
                });

            case TemplateLockConflictException locked:
                // Another officer holds the lock of the document that is rendered: two
                // officers do not render the same document at the same moment (A-18).
                // The code of it is its own, and the boundary of the CMS translates it
                // into the conflict that the contract of the web client declares.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "TemplateLockConflict",
                    Message = locked.Message,
                    CorrelationId = correlationId,
                });

            case TemplateVersionMismatchException mismatch:
                // The version does not belong to the template of the request: the pair
                // the caller names is not in the store, and the caller learns nothing
                // about the versions that are.
                return (StatusCodes.Status404NotFound, new ApiError
                {
                    Code = "NotFound",
                    Message = mismatch.Message,
                    CorrelationId = correlationId,
                });

            case TemplatePlaceholderRefusedException placeholder:
                // A name of a placeholder is not a name: the payload of the request
                // carries a placeholder that the platform refuses, and the refusal
                // names the field it came from.
                return (StatusCodes.Status400BadRequest, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = placeholder.Message,
                    CorrelationId = correlationId,
                    Details = [new ApiErrorDetail("Placeholders", placeholder.Message)],
                });

            case TemplateRefusalReasonRefusedException reason:
                // The reason of a refusal stays with the version, and the row that
                // carries it is bounded: a reason that does not fit is a payload that
                // cannot be read, and the refusal names the field it came from.
                //
                // The boundary of the request refuses it first, so this is the backstop
                // of a path that does not go through the validation of the request.
                return (StatusCodes.Status400BadRequest, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = reason.Message,
                    CorrelationId = correlationId,
                    Details = [new ApiErrorDetail("Reason", reason.Message)],
                });

            case TemplateContentChangedException moved:
                // The content of the template moved between the moment the caller read it
                // and the moment the caller wrote it: the caller holds a template that is
                // not there any more.
                return (StatusCodes.Status412PreconditionFailed, new ApiError
                {
                    Code = "ETagMismatch",
                    Message = moved.Message,
                    CorrelationId = correlationId,
                });

            case GraphSpecContentChangedException moved:
                // The content of the GraphSpec template moved between the moment the
                // caller read it and the moment the caller wrote it: the caller holds a
                // template that is not there any more.
                return (StatusCodes.Status412PreconditionFailed, new ApiError
                {
                    Code = "ETagMismatch",
                    Message = moved.Message,
                    CorrelationId = correlationId,
                });

            case GraphSpecFourEyesException fourEyes:
                // The approver of a version is its author: the four eyes of the baseline
                // (D6) are unconditional, and the refusal is the one of the caller.
                return (StatusCodes.Status403Forbidden, new ApiError
                {
                    Code = "PermissionDenied",
                    Message = fourEyes.Message,
                    CorrelationId = correlationId,
                });

            case GraphSpecNotInReviewException notInReview:
                // The version is not in the review: it was never sent to it, or it was
                // decided already. The state of the record forbids the decision.
                return (StatusCodes.Status409Conflict, new ApiError
                {
                    Code = "Conflict",
                    Message = notInReview.Message,
                    CorrelationId = correlationId,
                });

            case GraphSpecRefusalReasonRefusedException reason:
                // The reason of a refusal is the one thing the author has to read, and
                // the row that carries it is bounded.
                return (StatusCodes.Status400BadRequest, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = reason.Message,
                    CorrelationId = correlationId,
                    Details = [new ApiErrorDetail("Reason", reason.Message)],
                });

            case GraphSpecNameRefusedException name:
                // The name of a template is the name of a graph of the catalogue: a name
                // outside the catalogue is a template no run may ever walk.
                return (StatusCodes.Status400BadRequest, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = name.Message,
                    CorrelationId = correlationId,
                    Details = [new ApiErrorDetail("Name", name.Message)],
                });

            case GraphSpecDefinitionRefusedException definition:
                // The definition of a template is a graph the model may walk: an empty one
                // is no template, and one that is bigger than the payload of a run is a
                // definition that no run may carry.
                return (StatusCodes.Status400BadRequest, new ApiError
                {
                    Code = "ValidationFailed",
                    Message = definition.Message,
                    CorrelationId = correlationId,
                    Details = [new ApiErrorDetail("Definition", definition.Message)],
                });

            case PreconditionFailedException precondition:
                // The record moved on under the hand of the caller: the version it sent
                // is not the version of the row, and the write changed no row.
                return (StatusCodes.Status412PreconditionFailed, new ApiError
                {
                    Code = "ETagMismatch",
                    Message = precondition.Message,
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
                // A failure nobody expected: the caller is told that the request could not
                // be completed, and nothing else.
                return (StatusCodes.Status500InternalServerError, new ApiError
                {
                    Code = "UnexpectedError",
                    Message = "The request could not be completed.",
                    CorrelationId = correlationId,
                });
        }
    }
}
