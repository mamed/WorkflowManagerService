using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Application.Behaviors;

/// <summary>
/// Writes one audit record per request, including the ones that were denied or failed.
/// </summary>
public sealed class AuditBehavior<TRequest, TResponse>(
    IAuditWriter auditWriter,
    IActorContext actorContext,
    IClock clock)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public int Order => 5;

    public async Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is not IAuditableRequest auditable)
        {
            return await next(cancellationToken);
        }

        try
        {
            var response = await next(cancellationToken);
            await WriteAsync(auditable, AuditOutcome.Succeeded, null, cancellationToken);
            return response;
        }
        catch (AuthorizationDeniedException denied)
        {
            // The refusal says what was refused: the record of it says why. A record that
            // cannot be written must not hide the refusal - the caller needs to know that
            // it was refused, and the failure of the record travels with it.
            try
            {
                await WriteAsync(auditable, AuditOutcome.Denied, denied.Message, cancellationToken);
            }
            catch (Exception auditFailure)
            {
                denied.Data["auditFailure"] = auditFailure;
            }

            throw;
        }
        catch (Exception failure)
        {
            // The original failure is the one the caller needs; an audit write that also
            // fails is attached to it rather than replacing it.
            try
            {
                await WriteAsync(auditable, AuditOutcome.Failed, failure.Message, cancellationToken);
            }
            catch (Exception auditFailure)
            {
                throw new AggregateException(
                    "The operation failed and its audit record could not be written.",
                    failure,
                    auditFailure);
            }

            throw;
        }
    }

    private Task WriteAsync(
        IAuditableRequest auditable,
        AuditOutcome outcome,
        string? reason,
        CancellationToken cancellationToken)
    {
        // The record says what was changed, and why the request did not go through.
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var detail in auditable.AuditDetails())
        {
            metadata[detail.Key] = detail.Value;
        }

        if (reason is not null)
        {
            metadata["reason"] = reason;
        }

        return auditWriter.WriteAsync(
            AuditEvent.Create(
                tenantId: actorContext.TenantId ?? string.Empty,
                correlationId: actorContext.CorrelationId,
                action: auditable.Action,
                resourceType: auditable.ResourceType,
                resourceId: auditable.ResourceId,
                outcome: outcome,
                timestampUtc: clock.UtcNow,
                actorUserId: actorContext.UserId,
                metadata: metadata),
            cancellationToken);
    }
}
