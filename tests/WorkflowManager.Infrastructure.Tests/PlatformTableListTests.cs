using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WorkflowManager.Infrastructure.Observability;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The list of the tables of the platform, published for the services that write into
/// the same database.
/// </summary>
/// <remarks>
/// The table of the audit trail is one of them, and it is the one table another service
/// may extend: the audit trail of the Correspondence Management System is the audit
/// trail of the platform, rebuilt in place. Every other table of the platform keeps its
/// name to itself.
/// <para>
/// The list is published as a file of the repository and a test keeps it in step with the
/// model of the platform: a table that is added to the platform and not to the list makes
/// the test fail, so the list can never name fewer tables than there are.
/// </para>
/// </remarks>
public class PlatformTableListTests
{
    /// <summary>The file the list is published in, next to the binaries of the test.</summary>
    private const string PublishedFile = "platform-tables.json";

    [Fact]
    public void The_published_list_is_the_list_of_the_tables_of_the_platform()
    {
        var options = new DbContextOptionsBuilder<WorkflowManagerDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only")
            .Options;

        using var context = new WorkflowManagerDbContext(options);

        var tables = context.Model.GetEntityTypes()
            .Select(entity => entity.GetTableName())
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            // The table of the diagnostic logs is not a table of the model: the sink
            // writes into it and the platform brings it up.
            .Append(DiagnosticLogTable.Name)
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(tables, Published());
    }

    [Fact]
    public void The_published_list_names_the_table_of_the_audit_trail()
    {
        // The audit trail is the one table another service may extend, and it may only
        // extend it if the platform says that it is there.
        Assert.Contains("audit_events", Published());
    }

    [Fact]
    public void Every_table_the_platform_stores_for_the_cms_is_there()
    {
        // The tables of the CMS are stored by the platform, and they are named apart: a
        // name of the platform may not be taken, and the tables of the CMS are not the
        // tables of the platform.
        var cmsTables = PublishedCmsTables();

        Assert.NotEmpty(cmsTables);

        foreach (var table in cmsTables)
        {
            Assert.Contains(table, Published());
        }
    }

    /// <summary>The tables of the published list, as they are written in it.</summary>
    private static string[] Published()
    {
        return Read("tables");
    }

    /// <summary>The tables the platform stores on behalf of the CMS.</summary>
    private static string[] PublishedCmsTables()
    {
        return Read("cmsTables");
    }

    private static string[] Read(string property)
    {
        var path = Path.Combine(AppContext.BaseDirectory, PublishedFile);

        Assert.True(File.Exists(path), $"The list of the tables is not there: {path}");

        using var document = JsonDocument.Parse(File.ReadAllText(path));

        return document.RootElement
            .GetProperty(property)
            .EnumerateArray()
            .Select(table => table.GetString() ?? string.Empty)
            .ToArray();
    }
}
