using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The trail of the platform: one record per request, and a record that cannot be
/// written never replaces the answer of the request.
/// </summary>
public class AuditBehaviorTests
{
    /// <summary>
    /// The caller of the request has no tenant: the record still exists, and it says
    /// that the tenant of the caller was not known.
    /// </summary>
    [Fact]
    public async Task A_refusal_of_a_caller_without_a_tenant_is_the_refusal_and_leaves_a_record()
    {
        using var host = new TestHost();
        _ = WithoutTenant(host);

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(() =>
            host.Dispatcher.SendAsync<ListWorkflowDefinitionsRequest, ListWorkflowDefinitionsResponse>(
                new ListWorkflowDefinitionsRequest { TenantId = "tenant-1" },
                CancellationToken.None));

        Assert.Equal(PermissionKey.WorkflowDefinitionRead.Value, failure.Permission);

        var record = Assert.Single(host.Audit.Events);

        Assert.Equal(AuditOutcome.Denied, record.Outcome);
        Assert.Equal(AuditEvent.UnassignedTenant, record.TenantId);
    }

    /// <summary>
    /// The request failed its own validation and the caller had no tenant: the caller
    /// learns that the request was invalid, not that the record could not be written.
    /// </summary>
    [Fact]
    public async Task A_request_that_fails_its_own_validation_without_a_tenant_keeps_its_own_failure()
    {
        using var host = new TestHost();
        _ = WithoutTenant(host);

        var failure = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Dispatcher.SendAsync<StartWorkflowRequest, StartWorkflowResponse>(
                new StartWorkflowRequest
                {
                    DefinitionId = Guid.Empty,
                    TenantId = "tenant-1",
                },
                CancellationToken.None));

        Assert.Contains(failure.Failures, problem => problem.Field == nameof(StartWorkflowRequest.DefinitionId));

        var record = Assert.Single(host.Audit.Events);

        Assert.Equal(AuditOutcome.Failed, record.Outcome);
        Assert.Equal(AuditEvent.UnassignedTenant, record.TenantId);
    }

    /// <summary>
    /// The work was committed and the record of it could not be written: the caller has
    /// its answer, and no record says that the request failed when it did not.
    /// </summary>
    [Fact]
    public async Task A_record_that_cannot_be_written_after_the_commit_does_not_fail_the_request()
    {
        var writer = new WriterThatFailsOnSuccess();

        using var host = new TestHost(services => services.AddSingleton<IAuditWriter>(writer));
        _ = host.Actor;

        var response = await host.Dispatcher.SendAsync<SyncUserIdentityRequest, SyncUserIdentityResponse>(
            new SyncUserIdentityRequest
            {
                UserId = "user-1",
                TenantId = "tenant-1",
            },
            CancellationToken.None);

        Assert.Equal("user-1", response.UserId);

        var record = Assert.Single(writer.Events);

        Assert.Equal(AuditOutcome.Succeeded, record.Outcome);
    }

    /// <summary>
    /// The caller has a user but no tenant: the record of the request says that the
    /// tenant of the caller was not known.
    /// </summary>
    private static IActorContext WithoutTenant(TestHost host)
    {
        var actor = host.Get<IActorContext>();
        actor.UserId = "user-1";
        actor.CorrelationId = "corr-1";
        return actor;
    }

    /// <summary>
    /// A trail that is down for the record of a request that went through, but that
    /// takes the record of a request that failed.
    /// </summary>
    private sealed class WriterThatFailsOnSuccess : IAuditWriter
    {
        public List<AuditEvent> Events { get; } = [];

        public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent);

            if (auditEvent.Outcome == AuditOutcome.Succeeded)
            {
                throw new InvalidOperationException("The trail is down.");
            }

            return Task.CompletedTask;
        }
    }
}
