using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using WorkflowManager.Infrastructure.Observability;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Entities;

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
        var tables = Model().GetEntityTypes()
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

    [Fact]
    public void The_table_of_the_export_of_a_correspondence_is_a_table_of_the_platform_alone()
    {
        // The export of a correspondence is the work of the platform (§1.2 of the contract
        // of the boundary), and the table keeps the name it was released with. The export
        // of a box is a table of the CMS: the CMS creates it itself, the platform does not
        // store it, and it has a name of its own - so the name is named once, and the two
        // owners of the schema do not answer for one table.
        Assert.Contains("export_jobs", Published());
        Assert.DoesNotContain("export_jobs", PublishedCmsTables());
    }

    [Fact]
    public void The_table_of_the_export_of_a_correspondence_carries_the_columns_of_the_contract()
    {
        // The shape of the table is the shape of §1.2 and not the shape of the export of a
        // box: the columns of the one and the columns of the other are not the same, and a
        // table under this name with the columns of the other is a table of the CMS that
        // took a name of the platform.
        var job = Model().FindEntityType(typeof(ExportJobEntity));

        Assert.NotNull(job);

        var columns = job.GetProperties().Select(property => property.Name).ToArray();

        Assert.Contains("CorrespondenceId", columns);
        Assert.Contains("Kind", columns);
        Assert.Contains("ArtifactStorageKey", columns);
        Assert.Contains("ArtifactSha256", columns);
        Assert.Contains("ClaimedByUserId", columns);

        // The columns of the export of a box are not there: they are the columns of the
        // table of the CMS, and a table may not carry the columns of the other one.
        Assert.DoesNotContain("Scope", columns);
        Assert.DoesNotContain("BoxId", columns);
        Assert.DoesNotContain("RowsKey", columns);
        Assert.DoesNotContain("FencingToken", columns);

        // The identity of a job is scoped by the tenant, like every other identity of the
        // platform: two tenants may hold a job of the same identifier.
        var key = job.FindPrimaryKey()?.Properties.Select(property => property.Name).ToArray();

        Assert.Equal(new[] { "Id", "TenantId" }, key);
    }

    /// <summary>The model of the platform, as the migrator reads it.</summary>
    private static IModel Model()
    {
        var options = new DbContextOptionsBuilder<WorkflowManagerDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=workflow_manager;Username=workflow_manager;Password=change-me-local-only")
            .Options;

        using var context = new WorkflowManagerDbContext(options);

        return context.Model;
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
