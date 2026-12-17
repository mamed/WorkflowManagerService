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
        catch (AuthorizationDeniedException)
        {
            await WriteAsync(auditable, AuditOutcome.Denied, null, cancellationToken);
            throw;
        }
        catch (Exception failure)
        {
            // The original failure is the one the caller needs; an audit write that also
            // fails is attached to it rather than replacing it.
            try
            {
                await WriteAsync(auditable, AuditOutcome.Failed, null, cancellationToken);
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
        var metadata = reason is null
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal) { ["reason"] = reason };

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
