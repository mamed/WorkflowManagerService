using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.ReferenceNumbers;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Allocates the reference number of a correspondence out of the sequence of the CMS.
/// </summary>
/// <remarks>
/// The allocation is done in three steps, and they share the transaction of the request:
/// <list type="number">
/// <item>the placeholder of the draft is <strong>claimed</strong>, so a submit that is
/// retried finds the claim that is already there instead of taking another number;</item>
/// <item>the sequence hands out the <strong>next</strong> number, and the row of the
/// sequence is locked by that step until the transaction ends, so two submissions that
/// arrive at the same time cannot interleave into one sequence;</item>
/// <item>the number is <strong>written</strong> on the claim.</item>
/// </list>
/// A submit that is retried burns no number: the claim is found before the sequence is
/// touched at all.
/// </remarks>
public sealed class ReferenceNumberAllocator(WorkflowManagerDbContext context, IClock clock)
    : IReferenceNumberAllocator
{
    public async Task<ReferenceNumberAllocation> AllocateAsync(
        ReferenceNumberAllocationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // The moment is rounded to the precision the database stores it at, so the
        // first answer of an allocation and a replay of it carry the identical moment.
        var now = RoundToMicroseconds(clock.UtcNow);

        var claimed = await ClaimAsync(command, now, cancellationToken);

        if (claimed == 0)
        {
            // The placeholder is spent: the same placeholder always yields the same
            // number, and a placeholder that belongs to another correspondence is a
            // conflict.
            return await ReplayAsync(command, cancellationToken);
        }

        var sequence = await NextValueAsync(command, now, cancellationToken);

        var refNumber = ReferenceNumberFormat.Render(sequence.Prefix, sequence.NextValue, sequence.Width);

        // The number is written on the claim in the same transaction, so the row is
        // never there without its number.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "workflow_mgr"."ref_number_allocations"
               SET "RefNumber" = {refNumber}, "AllocatedAtUtc" = {now}
             WHERE "TenantId" = {command.TenantId}
               AND "DraftPlaceholder" = {command.DraftPlaceholder}
            """,
            cancellationToken);

        return new ReferenceNumberAllocation
        {
            TenantId = command.TenantId,
            CorrespondenceId = command.CorrespondenceId,
            DraftPlaceholder = command.DraftPlaceholder,
            RefNumber = refNumber,
            SequenceName = command.SequenceName,
            AllocatedAtUtc = now,
        };
    }

    /// <summary>
    /// Claims the placeholder of the draft.
    /// </summary>
    /// <returns>
    /// One when the claim was made by this request, zero when the placeholder was already
    /// claimed.
    /// </returns>
    /// <exception cref="ReferenceNumberConflictException">
    /// The correspondence already carries a reference number.
    /// </exception>
    private async Task<int> ClaimAsync(
        ReferenceNumberAllocationCommand command,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            // The claim is made with the number left empty: the number of the sequence is
            // taken after the claim, and the row is written in the same transaction, so
            // nobody ever reads a claim without its number.
            return await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "workflow_mgr"."ref_number_allocations"
                    ("TenantId", "DraftPlaceholder", "CorrespondenceId", "RefNumber", "SequenceName", "AllocatedAtUtc")
                VALUES ({command.TenantId}, {command.DraftPlaceholder}, {command.CorrespondenceId}, {string.Empty}, {command.SequenceName}, {now})
                ON CONFLICT ("TenantId", "DraftPlaceholder") DO NOTHING
                """,
                cancellationToken);
        }
        catch (Exception failure) when (IsUniqueViolation(failure))
        {
            // The correspondence carries a reference number already: the rule of the
            // database is stronger than the claim of the placeholder, and the request is
            // refused as a conflict.
            throw new ReferenceNumberConflictException(
                "The correspondence already carries a reference number.",
                failure);
        }
    }

    /// <summary>
    /// Gives back the allocation the placeholder already carries.
    /// </summary>
    /// <exception cref="ReferenceNumberConflictException">
    /// The placeholder belongs to another correspondence.
    /// </exception>
    private async Task<ReferenceNumberAllocation> ReplayAsync(
        ReferenceNumberAllocationCommand command,
        CancellationToken cancellationToken)
    {
        var stored = await context.ReferenceNumberAllocations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                allocation =>
                    allocation.TenantId == command.TenantId &&
                    allocation.DraftPlaceholder == command.DraftPlaceholder,
                cancellationToken);

        if (stored is null)
        {
            // The claim is not there: the row was removed after it was read, which the
            // platform never does. The request is refused rather than answered with a
            // number that belongs to nobody.
            throw new ReferenceNumberConflictException(
                "The placeholder of the draft does not carry a reference number.");
        }

        if (stored.CorrespondenceId != command.CorrespondenceId)
        {
            throw new ReferenceNumberConflictException(
                "The placeholder of the draft is already spent by another correspondence.");
        }

        if (string.IsNullOrWhiteSpace(stored.RefNumber))
        {
            // The claim and the number are written in the same transaction, so a claim
            // without its number is a failure of the platform and not a fact about the
            // request.
            throw new InvalidOperationException(
                $"The allocation of the placeholder {command.DraftPlaceholder} carries no reference number.");
        }

        return new ReferenceNumberAllocation
        {
            TenantId = stored.TenantId,
            CorrespondenceId = stored.CorrespondenceId,
            DraftPlaceholder = stored.DraftPlaceholder,
            RefNumber = stored.RefNumber,
            SequenceName = stored.SequenceName,
            AllocatedAtUtc = stored.AllocatedAtUtc,
        };
    }

    /// <summary>
    /// Takes the next number of the sequence.
    /// </summary>
    /// <remarks>
    /// The row of the sequence is locked by the update until the transaction of the
    /// request ends, so two requests that arrive at the same time are given two
    /// different numbers and not one.
    /// </remarks>
    private async Task<Entities.ReferenceNumberSequenceEntity> NextValueAsync(
        ReferenceNumberAllocationCommand command,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // The row of the sequence is created when it is not there: a tenant that
        // allocates its first reference number does not have to seed a table by hand.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "workflow_mgr"."ref_number_sequences"
                ("TenantId", "SequenceName", "NextValue", "Prefix", "Width", "UpdatedAtUtc")
            VALUES ({command.TenantId}, {command.SequenceName}, {0L}, {ReferenceNumberFormat.DefaultPrefix}, {ReferenceNumberFormat.DefaultWidth}, {now})
            ON CONFLICT ("TenantId", "SequenceName") DO NOTHING
            """,
            cancellationToken);

        var updated = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "workflow_mgr"."ref_number_sequences"
               SET "NextValue" = "NextValue" + 1, "UpdatedAtUtc" = {now}
             WHERE "TenantId" = {command.TenantId}
               AND "SequenceName" = {command.SequenceName}
            """,
            cancellationToken);

        if (updated == 0)
        {
            throw new InvalidOperationException(
                $"The sequence '{command.SequenceName}' of the tenant '{command.TenantId}' is not there.");
        }

        // The row is read after the update: the lock of the update is held by this
        // transaction, so the value that is read is the one this request took.
        return await context.ReferenceNumberSequences
            .AsNoTracking()
            .SingleAsync(
                sequence =>
                    sequence.TenantId == command.TenantId &&
                    sequence.SequenceName == command.SequenceName,
                cancellationToken);
    }

    /// <summary>
    /// Whether the write broke a uniqueness rule of the database.
    /// </summary>
    private static bool IsUniqueViolation(Exception failure) =>
        failure is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
        || failure is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } };

    /// <summary>
    /// Rounds a moment to the precision the database stores it at: to the nearest
    /// microsecond, with ties to even, the way PostgreSQL rounds a value written to a
    /// <c>timestamp with time zone</c> column.
    /// </summary>
    /// <remarks>
    /// A moment that is not rounded carries a sub-microsecond part the database drops.
    /// The first answer of an allocation carries the moment in memory and a replay of
    /// it carries the moment the database stored, so the two are identical only when
    /// the moment in memory is already what the database stores.
    /// </remarks>
    private static DateTimeOffset RoundToMicroseconds(DateTimeOffset moment)
    {
        // Ten ticks are one microsecond: the precision of the column.
        const long ticksPerMicrosecond = 10L;
        long ticks = moment.UtcTicks;
        long remainder = ticks % ticksPerMicrosecond;
        long rounded = ticks - remainder;

        // Round up when the remainder is past the half, and on an exact half when the
        // microsecond it would land on is odd - ties to even, the way PostgreSQL rounds.
        bool roundsUp = remainder * 2 > ticksPerMicrosecond
            || (remainder * 2 == ticksPerMicrosecond && (rounded / ticksPerMicrosecond) % 2 != 0);

        if (roundsUp)
        {
            rounded += ticksPerMicrosecond;
        }

        return new DateTimeOffset(new DateTime(rounded, DateTimeKind.Utc), TimeSpan.Zero);
    }
}
