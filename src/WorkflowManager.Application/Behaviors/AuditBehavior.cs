using Microsoft.Extensions.Logging;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Application.Behaviors;

/// <summary>
/// Writes one audit record per request, including the ones that were denied or failed.
/// </summary>
/// <remarks>
/// The behavior is the outermost of the pipeline, so its record is written after the
/// transaction of the request has been committed. A record that cannot be written at
/// that point does not undo the work that was committed, and the caller has already
/// been answered: the failure of the record is reported and the answer stands.
/// </remarks>
public sealed class AuditBehavior<TRequest, TResponse>(
    IAuditWriter auditWriter,
    IActorContext actorContext,
    IClock clock,
    ILogger<AuditBehavior<TRequest, TResponse>> logger)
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

        TResponse response;

        try
        {
            response = await next(cancellationToken);
        }
        catch (AuthorizationDeniedException denied)
        {
            // The refusal says what was refused: the record of it says why. A record that
            // cannot be written must not hide the refusal - the caller needs to know that
            // it was refused, and the failure of the record travels with it.
            await WriteSafelyAsync(auditable, AuditOutcome.Denied, denied.Message, denied, cancellationToken);

            throw;
        }
        catch (Exception failure)
        {
            // The original failure is the one the caller needs; an audit write that also
            // fails is attached to it rather than replacing it.
            await WriteSafelyAsync(auditable, AuditOutcome.Failed, failure.Message, failure, cancellationToken);

            throw;
        }

        // The work is done and the transaction is committed. A record that cannot be
        // written now must not turn a committed request into a failure: the caller has
        // been answered already, and the failure of the record is reported.
        //
        // A write that changed more than one thing left more than one record behind, and
        // the records of the response are written **first**: they are the steps that came
        // before the record of the request — the signature of an item that was signed on
        // the way comes before its sending.
        await WriteCarriedRecordsAsync(response, auditable, cancellationToken);

        await WriteSucceededAsync(auditable, cancellationToken);

        return response;
    }

    /// <summary>
    /// Writes the records the response carries, besides the record of the request.
    /// </summary>
    /// <remarks>
    /// A record that cannot be written is reported and does not fail the request: the
    /// work is committed and the caller has been answered already.
    /// </remarks>
    private async Task WriteCarriedRecordsAsync(
        TResponse response,
        IAuditableRequest auditable,
        CancellationToken cancellationToken)
    {
        if (response is not ICarriesAuditRecords carried)
        {
            return;
        }

        foreach (var record in carried.AdditionalAuditRecords)
        {
            try
            {
                await WriteEventAsync(
                    record.Action,
                    auditable.ResourceType,
                    auditable.ResourceId,
                    record.Details,
                    AuditOutcome.Succeeded,
                    null,
                    cancellationToken);
            }
            catch (Exception auditFailure)
            {
                logger.LogError(
                    auditFailure,
                    "The audit record of the action {Action} could not be written after the commit.",
                    record.Action);
            }
        }
    }

    /// <summary>
    /// Writes the record of a request that did not go through. The record says what was
    /// changed, and why the request did not go through.
    /// </summary>
    private async Task WriteSafelyAsync(
        IAuditableRequest auditable,
        AuditOutcome outcome,
        string? reason,
        Exception failure,
        CancellationToken cancellationToken)
    {
        try
        {
            await WriteAsync(auditable, outcome, reason, cancellationToken);
        }
        catch (Exception auditFailure)
        {
            // The failure of the record travels with the failure of the request: it does
            // not replace it, and it is not lost.
            failure.Data["auditFailure"] = auditFailure;

            logger.LogError(
                auditFailure,
                "The audit record of the request {Action} could not be written.",
                auditable.Action);
        }
    }

    /// <summary>
    /// Writes the record of a request that went through. A failure of the write is
    /// reported and the answer of the request stands.
    /// </summary>
    private async Task WriteSucceededAsync(IAuditableRequest auditable, CancellationToken cancellationToken)
    {
        try
        {
            await WriteAsync(auditable, AuditOutcome.Succeeded, null, cancellationToken);
        }
        catch (Exception auditFailure)
        {
            logger.LogError(
                auditFailure,
                "The audit record of the request {Action} could not be written after the commit.",
                auditable.Action);
        }
    }

    private Task WriteAsync(
        IAuditableRequest auditable,
        AuditOutcome outcome,
        string? reason,
        CancellationToken cancellationToken) =>
        WriteEventAsync(
            auditable.Action,
            auditable.ResourceType,
            auditable.ResourceId,
            auditable.AuditDetails(),
            outcome,
            reason,
            cancellationToken);

    /// <summary>
    /// Writes one record of the trail.
    /// </summary>
    private Task WriteEventAsync(
        string action,
        string resourceType,
        string resourceId,
        IReadOnlyDictionary<string, string> details,
        AuditOutcome outcome,
        string? reason,
        CancellationToken cancellationToken)
    {
        // The record says what was changed, and why the request did not go through.
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var detail in details)
        {
            metadata[detail.Key] = detail.Value;
        }

        if (reason is not null)
        {
            metadata["reason"] = reason;
        }

        // A caller without a tenant still leaves a record: the record says that the
        // tenant of the caller was not known. A record that cannot even be created
        // would hide the failure it is meant to explain.
        var tenantId = string.IsNullOrWhiteSpace(actorContext.TenantId)
            ? AuditEvent.UnassignedTenant
            : actorContext.TenantId;

        return auditWriter.WriteAsync(
            AuditEvent.Create(
                tenantId: tenantId,
                correlationId: actorContext.CorrelationId,
                action: action,
                resourceType: resourceType,
                resourceId: resourceId,
                outcome: outcome,
                timestampUtc: clock.UtcNow,
                actorUserId: actorContext.UserId,
                metadata: metadata),
            cancellationToken);
    }
}
