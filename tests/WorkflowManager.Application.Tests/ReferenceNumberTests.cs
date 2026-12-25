using WorkflowManager.Application.ReferenceNumbers;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.ReferenceNumbers;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The allocation of the reference number of a correspondence: the number is taken once,
/// on submit, and a submit that is retried cannot burn a second one.
/// </summary>
public class ReferenceNumberTests
{
    private static readonly Guid Correspondence = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly Guid Placeholder = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task The_number_is_allocated_for_the_correspondence_of_the_caller()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var response = await AllocateAsync(host);

        Assert.Equal(Correspondence, response.CorrespondenceId);
        Assert.Equal(Placeholder, response.DraftPlaceholder);
        Assert.Equal("DGS/000001", response.RefNumber);
        Assert.Equal(ReferenceNumberFormat.DefaultSequenceName, response.SequenceName);
    }

    [Fact]
    public async Task The_same_placeholder_always_yields_the_same_number()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var first = await AllocateAsync(host);
        var second = await AllocateAsync(host);

        Assert.Equal(first.RefNumber, second.RefNumber);
    }

    [Fact]
    public async Task A_caller_without_the_permission_does_not_allocate_a_number()
    {
        using var host = new TestHost();
        _ = host.Actor;

        var failure = await Assert.ThrowsAsync<AuthorizationDeniedException>(
            () => AllocateAsync(host));

        Assert.Equal(PermissionKey.WorkflowReferenceNumberAllocate.Value, failure.Permission);
    }

    [Fact]
    public async Task A_write_without_a_key_of_idempotency_is_refused()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        var failure = await Assert.ThrowsAsync<ValidationException>(
            () => host.Dispatcher.SendAsync<AllocateReferenceNumberRequest, AllocateReferenceNumberResponse>(
                new AllocateReferenceNumberRequest
                {
                    TenantId = "tenant-1",
                    CorrespondenceId = Correspondence,
                    DraftPlaceholder = Placeholder,
                    IdempotencyKey = string.Empty,
                },
                CancellationToken.None));

        Assert.Contains(failure.Failures, entry => entry.Field == nameof(AllocateReferenceNumberRequest.IdempotencyKey));
    }

    [Fact]
    public async Task The_allocation_is_written_in_the_transaction_of_the_request()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        await AllocateAsync(host);

        // The claim of the placeholder and the number of the sequence are written
        // together, or not at all: the flush opens the transaction before the allocation.
        Assert.Equal(1, host.UnitOfWork.Flushes);
    }

    [Fact]
    public async Task The_tenant_of_the_caller_is_the_tenant_of_the_correspondence()
    {
        using var host = new TestHost();
        _ = host.Actor;

        Grant(host);

        await AllocateAsync(host);

        var command = Assert.Single(host.ReferenceNumbers.Commands);

        Assert.Equal("tenant-1", command.TenantId);
        Assert.Equal(Correspondence, command.CorrespondenceId);
        Assert.Equal(Placeholder, command.DraftPlaceholder);
    }

    /// <summary>Grants the permission of the allocation to the caller of the test.</summary>
    private static void Grant(TestHost host) =>
        AclTestData.Grant(
            host.Acls,
            "tenant-1",
            "user-1",
            SubjectType.User,
            PermissionKey.WorkflowReferenceNumberAllocate);

    /// <summary>Allocates the reference number of the correspondence of the test.</summary>
    private static Task<AllocateReferenceNumberResponse> AllocateAsync(TestHost host) =>
        host.Dispatcher.SendAsync<AllocateReferenceNumberRequest, AllocateReferenceNumberResponse>(
            new AllocateReferenceNumberRequest
            {
                TenantId = "tenant-1",
                CorrespondenceId = Correspondence,
                DraftPlaceholder = Placeholder,
                IdempotencyKey = "a-key-of-the-write",
            },
            CancellationToken.None);
}
