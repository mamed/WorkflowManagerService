using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.ReferenceNumbers;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The allocation of the reference numbers, against the real database: the sequence hands
/// out one number at a time, and the placeholder of a draft makes the allocation
/// idempotent.
/// </summary>
public class ReferenceNumberAllocationTests
{
    private static readonly Guid First = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static readonly Guid Second = Guid.Parse("55555555-5555-5555-5555-555555555555");

    [PostgresFact]
    public async Task The_number_is_taken_from_the_sequence_of_the_tenant()
    {
        using var host = new IntegrationTestHost();

        var allocation = await AllocateAsync(host, First, Guid.NewGuid());

        Assert.Equal("DGS/000001", allocation.RefNumber);
        Assert.Equal(ReferenceNumberFormat.DefaultSequenceName, allocation.SequenceName);
        Assert.Equal("tenant-1", allocation.TenantId);
    }

    [PostgresFact]
    public async Task The_same_placeholder_yields_the_same_number_and_burns_none()
    {
        using var host = new IntegrationTestHost();

        var placeholder = Guid.NewGuid();

        var first = await AllocateAsync(host, First, placeholder);
        var second = await AllocateAsync(host, First, placeholder);

        Assert.Equal(first.RefNumber, second.RefNumber);

        // The sequence has not moved: a submit that is retried cannot burn a number.
        Assert.Equal(1, await SequenceValueAsync(host));
    }

    [PostgresFact]
    public async Task Two_correspondences_get_two_different_numbers()
    {
        using var host = new IntegrationTestHost();

        var first = await AllocateAsync(host, First, Guid.NewGuid());
        var second = await AllocateAsync(host, Second, Guid.NewGuid());

        Assert.NotEqual(first.RefNumber, second.RefNumber);
        Assert.Equal("DGS/000001", first.RefNumber);
        Assert.Equal("DGS/000002", second.RefNumber);
    }

    [PostgresFact]
    public async Task A_placeholder_that_belongs_to_another_correspondence_is_a_conflict()
    {
        using var host = new IntegrationTestHost();

        var placeholder = Guid.NewGuid();

        await AllocateAsync(host, First, placeholder);

        var failure = await Assert.ThrowsAsync<ReferenceNumberConflictException>(
            () => AllocateAsync(host, Second, placeholder));

        Assert.Contains("another correspondence", failure.Message, StringComparison.Ordinal);

        // The conflict burned no number either.
        Assert.Equal(1, await SequenceValueAsync(host));
    }

    [PostgresFact]
    public async Task A_correspondence_carries_one_number()
    {
        using var host = new IntegrationTestHost();

        await AllocateAsync(host, First, Guid.NewGuid());

        // A second placeholder for the same correspondence is a conflict: the reference
        // of a correspondence is allocated once and never changes.
        await Assert.ThrowsAsync<ReferenceNumberConflictException>(
            () => AllocateAsync(host, First, Guid.NewGuid()));

        Assert.Equal(1, await SequenceValueAsync(host));
    }

    [PostgresFact]
    public async Task Two_submissions_at_the_same_time_get_two_different_numbers()
    {
        using var host = new IntegrationTestHost();

        // The two submissions stand for two requests: they have their own scope and
        // their own connection, and they arrive at the same time.
        var gate = new TaskCompletionSource();
        var ready = 0;

        async Task<ReferenceNumberAllocation> SubmitAsync(Guid correspondenceId, Guid placeholder)
        {
            // The two submissions wait for each other, so they really are at the same
            // time and not one after the other.
            if (Interlocked.Increment(ref ready) == 2)
            {
                gate.SetResult();
            }

            await gate.Task;

            return await AllocateInScopeAsync(host, correspondenceId, placeholder);
        }

        var allocations = await Task.WhenAll(
            SubmitAsync(First, Guid.NewGuid()),
            SubmitAsync(Second, Guid.NewGuid()));

        Assert.Equal(2, allocations.Select(allocation => allocation.RefNumber).Distinct().Count());
        Assert.Equal(2, await SequenceValueAsync(host));
    }

    /// <summary>
    /// Allocates the reference number of a correspondence, in the scope of the host.
    /// </summary>
    /// <remarks>
    /// The request opens its transaction before the allocation and commits it afterwards,
    /// the way the handler of the platform does it.
    /// </remarks>
    private static async Task<ReferenceNumberAllocation> AllocateAsync(
        IntegrationTestHost host,
        Guid correspondenceId,
        Guid placeholder)
    {
        using var scope = host.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var allocator = scope.ServiceProvider.GetRequiredService<IReferenceNumberAllocator>();

        await unitOfWork.FlushAsync(CancellationToken.None);

        var allocation = await allocator.AllocateAsync(
            new ReferenceNumberAllocationCommand(
                "tenant-1",
                correspondenceId,
                placeholder,
                ReferenceNumberFormat.DefaultSequenceName),
            CancellationToken.None);

        await unitOfWork.CommitAsync(CancellationToken.None);

        return allocation;
    }

    /// <summary>
    /// Allocates the reference number in a scope of its own, so two allocations can run at
    /// the same time.
    /// </summary>
    private static async Task<ReferenceNumberAllocation> AllocateInScopeAsync(
        IntegrationTestHost host,
        Guid correspondenceId,
        Guid placeholder)
    {
        using var scope = host.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var allocator = scope.ServiceProvider.GetRequiredService<IReferenceNumberAllocator>();

        await unitOfWork.FlushAsync(CancellationToken.None);

        var allocation = await allocator.AllocateAsync(
            new ReferenceNumberAllocationCommand(
                "tenant-1",
                correspondenceId,
                placeholder,
                ReferenceNumberFormat.DefaultSequenceName),
            CancellationToken.None);

        await unitOfWork.CommitAsync(CancellationToken.None);

        return allocation;
    }

    /// <summary>The number the sequence of the tenant has handed out.</summary>
    private static async Task<long> SequenceValueAsync(IntegrationTestHost host)
    {
        await using var context = host.Get<WorkflowManagerDbContext>();

        return await context.ReferenceNumberSequences
            .AsNoTracking()
            .Where(sequence => sequence.TenantId == "tenant-1")
            .Select(sequence => sequence.NextValue)
            .SingleAsync();
    }
}
