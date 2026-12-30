using Microsoft.Extensions.Logging;
using WorkflowManager.Application.Jobs;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Jobs;

/// <summary>
/// The job that keeps the partitions of the audit trail in step with the calendar.
/// </summary>
/// <remarks>
/// The trail is split into one partition per month, and a month that has no partition
/// collects its records where they cannot be moved afterwards. The run that brings the
/// schema up creates the partitions, but the calendar moves on: this round pre-creates the
/// months that come and it gives every partition its triggers.
/// <para>
/// The round is also the one that says when the partition that takes what no month takes
/// receives a record: a record there is a record of a month that had no partition of its
/// own when it was written, and the window was not kept in step with the calendar. The
/// baseline names an alert for that fact, and the round reports it - a deployment watches
/// the log of the round and alerts on it.
/// </para>
/// <para>
/// The round runs with the connection of the platform, which is the connection that owns
/// the schema in a deployment that does not split it. A deployment that splits its
/// database names the connection that may create the partitions -
/// <c>ConnectionStrings:WorkflowManagerAuditMaintenance</c> - and the role of that
/// connection must own the trail, because PostgreSQL refuses a partition of a table a
/// role does not own.
/// </para>
/// <para>
/// A round that fails is reported: the failure is written to the log of the round and the
/// round is left to fail, so the scheduler records it and tries it again. A deployment
/// watches the log of the round and alerts on the failure, the way it alerts on the
/// records that land in the partition of the unknown.
/// </para>
/// </remarks>
public sealed class AuditPartitionMaintenanceJobHandler(
    AuditPartitionEnsurer partitions,
    IClock clock,
    ILogger<AuditPartitionMaintenanceJobHandler> logger) : IPlatformInternalJobHandler
{
    public string JobName => WorkflowJobNames.AuditPartitionMaintenance;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        try
        {
            var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

            await partitions.EnsureAsync(today, cancellationToken);

            var defaultPartitionRows = await partitions.CountDefaultPartitionRowsAsync(cancellationToken);

            if (defaultPartitionRows > 0)
            {
                // A record of the partition that takes what no month takes is a record of a
                // month that had no partition of its own: the window was not kept in step with
                // the calendar. The record is never moved - the trail is appended - so the
                // round reports the fact and the deployment alerts on it.
                logger.LogWarning(
                    "{Count} record(s) of the audit trail landed in the default partition: the partitions were not in step with the calendar.",
                    defaultPartitionRows);
            }
            else
            {
                logger.LogDebug("The partitions of the audit trail are in step with the calendar.");
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // The round failed: the partitions were not brought in step with the calendar.
            // The failure is written to the log of the round - the deployment alerts on it -
            // and the round is left to fail, so the scheduler records it and tries it again.
            logger.LogError(
                failure,
                "The round that keeps the partitions of the audit trail in step with the calendar failed.");

            throw;
        }
    }
}
