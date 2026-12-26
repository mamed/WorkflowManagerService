using Microsoft.Extensions.DependencyInjection;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The state of a caller, against the real PostgreSQL: the verdict is remembered for the
/// scope of the request, and the next scope reads the row again.
/// </summary>
public class CallerStateReaderTests : IAsyncLifetime
{
    private const string TenantId = "tenant-state";

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();
        PostgresDatabase.ResetPlatformTables();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_scope_remembers_the_verdict_and_the_next_scope_reads_the_row_again()
    {
        using var host = new IntegrationTestHost();
        var users = host.Get<IAdminRecordRepository>();

        await users.SaveUserAsync(
            User.Create(
                "user-state",
                string.Empty,
                "user-state",
                "user-state@example.gov",
                "The user",
                TenantId),
            CancellationToken.None);
        await host.Get<IUnitOfWork>().CommitAsync(CancellationToken.None);

        var reader = host.Get<ICallerStateReader>();
        Assert.True(await reader.IsActiveAsync(TenantId, "user-state", CancellationToken.None));

        // Another request disables the user. The reader of the first scope is the same
        // object as long as the scope lives, so it answers with the verdict it read.
        using (var other = host.CreateScope())
        {
            await other.ServiceProvider
                .GetRequiredService<IAdminRecordRepository>()
                .DisableUserAsync(TenantId, "user-state", CancellationToken.None);
            await other.ServiceProvider
                .GetRequiredService<IUnitOfWork>()
                .CommitAsync(CancellationToken.None);
        }

        Assert.True(await reader.IsActiveAsync(TenantId, "user-state", CancellationToken.None));

        // A new scope is a new request: it reads the row again.
        using var next = host.CreateScope();
        var freshReader = next.ServiceProvider.GetRequiredService<ICallerStateReader>();

        Assert.False(await freshReader.IsActiveAsync(TenantId, "user-state", CancellationToken.None));
    }

    [PostgresFact]
    public async Task A_caller_with_no_row_is_active()
    {
        using var host = new IntegrationTestHost();
        var reader = host.Get<ICallerStateReader>();

        Assert.True(await reader.IsActiveAsync(TenantId, "user-unknown", CancellationToken.None));
    }
}
