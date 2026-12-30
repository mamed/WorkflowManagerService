using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.ReferenceNumbers;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The request-level idempotency of the reference-number allocations, against the real
/// database: the deduplication is scoped to <c>(tenant_id, request_key)</c> and it is
/// retained for seven days (CMS-P1-TS-001 §1.2).
/// </summary>
/// <remarks>
/// A request that is retried - the same tenant and the same key of the write - answers
/// with the allocation that was made the first time, and no second number of the sequence
/// is burned. The retention window is the seven days of the specification: an allocation
/// that is older than the window is not replayed by the request-level store any more (the
/// placeholder claim underneath still yields the same number).
/// </remarks>
public class RefNumberIdempotencyTests
{
    private static readonly Guid Correspondence = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private static readonly Guid Placeholder = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private static readonly DateTimeOffset RecordedAt = new(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);

    [PostgresFact]
    public async Task A_recorded_allocation_is_replayed_within_the_retention_window()
    {
        using var host = new IntegrationTestHost();
        using var scope = host.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IRefNumberIdempotencyStore>();

        var allocation = Allocation("DGS/000001");

        await store.RecordAsync("tenant-1", "the-key", allocation, RecordedAt, CancellationToken.None);

        // A retry one day later: the allocation is within the seven-day window, so the
        // store answers with the allocation that was made.
        var replay = await store.TryReplayAsync(
            "tenant-1",
            "the-key",
            RecordedAt.AddDays(1),
            CancellationToken.None);

        Assert.NotNull(replay);
        Assert.Equal("DGS/000001", replay!.RefNumber);
        Assert.Equal(Correspondence, replay.CorrespondenceId);
        Assert.Equal(Placeholder, replay.DraftPlaceholder);
    }

    [PostgresFact]
    public async Task An_allocation_older_than_the_retention_window_is_not_replayed()
    {
        using var host = new IntegrationTestHost();
        using var scope = host.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IRefNumberIdempotencyStore>();

        await store.RecordAsync("tenant-1", "the-key", Allocation("DGS/000001"), RecordedAt, CancellationToken.None);

        // A retry eight days later: the allocation is older than the seven-day window, so
        // the request-level store does not answer with it any more.
        var replay = await store.TryReplayAsync(
            "tenant-1",
            "the-key",
            RecordedAt.AddDays(8),
            CancellationToken.None);

        Assert.Null(replay);
    }

    [PostgresFact]
    public async Task The_deduplication_is_scoped_to_the_tenant()
    {
        using var host = new IntegrationTestHost();
        using var scope = host.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IRefNumberIdempotencyStore>();

        await store.RecordAsync("tenant-1", "the-key", Allocation("DGS/000001"), RecordedAt, CancellationToken.None);

        // Another tenant that happens to use the same key: the deduplication is scoped to
        // (tenant_id, request_key), so the key of another tenant is a different request.
        var replay = await store.TryReplayAsync(
            "tenant-2",
            "the-key",
            RecordedAt.AddDays(1),
            CancellationToken.None);

        Assert.Null(replay);
    }

    [PostgresFact]
    public async Task A_key_that_was_never_used_is_not_replayed()
    {
        using var host = new IntegrationTestHost();
        using var scope = host.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IRefNumberIdempotencyStore>();

        var replay = await store.TryReplayAsync(
            "tenant-1",
            "a-key-that-was-never-used",
            RecordedAt,
            CancellationToken.None);

        Assert.Null(replay);
    }

    private static ReferenceNumberAllocation Allocation(string refNumber) =>
        new()
        {
            TenantId = "tenant-1",
            CorrespondenceId = Correspondence,
            DraftPlaceholder = Placeholder,
            RefNumber = refNumber,
            SequenceName = "correspondence",
            AllocatedAtUtc = RecordedAt,
        };
}
