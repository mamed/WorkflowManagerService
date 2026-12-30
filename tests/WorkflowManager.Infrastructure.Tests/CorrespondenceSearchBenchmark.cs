using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Repositories;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The search of the store, measured against a corpus of a hundred thousand pages.
/// </summary>
/// <remarks>
/// The test is a **measurement**, not a gate: the time is written to the output of the
/// test, and the assertion is that the search answers at all. A time that is written
/// down and not asserted is a number a reader can check on the machine it was taken on,
/// and a number that is asserted is a number that fails the build when the machine is
/// slow or the corpus is small.
/// </remarks>
public sealed class CorrespondenceSearchBenchmark
{
    [PostgresFact]
    public async Task The_search_of_a_hundred_thousand_pages()
    {
        using var host = new IntegrationTestHost();

        await SeedAsync(host, 100_000);

        foreach (var words in new[]
        {
            "المبالغ المستحقة",
            "المراسلات",
            "xyzzy",
            "الماليه",
            "مراسله رقم 4242",
        })
        {
            var started = System.Diagnostics.Stopwatch.StartNew();

            var page = await host.Get<ICorrespondenceSearchRepository>().SearchAsync(
                new CorrespondenceSearchQuery
                {
                    TenantId = "tenant-bench",
                    UserId = "user-1",
                    Words = words,
                    AllowedLevels = CorrespondenceLevelRules.AllowedLevels(includeRestricted: false),
                },
                new PageRequest(1, 50),
                CancellationToken.None);

            started.Stop();

            Console.WriteLine(
                $"BENCH {words,-24} {started.ElapsedMilliseconds,6} ms  hits={page.Total}");
        }

        // The second round of the same queries: the plans are cached and the pages are
        // warm, so the numbers are the cost of the query and not the cost of the first
        // touch of the table.
        foreach (var words in new[]
        {
            "المبالغ المستحقة",
            "المراسلات",
            "xyzzy",
            "الماليه",
            "مراسله رقم 4242",
        })
        {
            var started = System.Diagnostics.Stopwatch.StartNew();

            var page = await host.Get<ICorrespondenceSearchRepository>().SearchAsync(
                new CorrespondenceSearchQuery
                {
                    TenantId = "tenant-bench",
                    UserId = "user-1",
                    Words = words,
                    AllowedLevels = CorrespondenceLevelRules.AllowedLevels(includeRestricted: false),
                },
                new PageRequest(1, 50),
                CancellationToken.None);

            started.Stop();

            Console.WriteLine(
                $"BENCH warm {words,-19} {started.ElapsedMilliseconds,6} ms  hits={page.Total}");
        }
    }

    /// <summary>
    /// Writes a corpus of pages and the items they belong to.
    /// </summary>
    private static async Task SeedAsync(IntegrationTestHost host, int pages)
    {
        var context = host.Context;

        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO workflow_mgr.ocr_search_index
              ("Id", "TenantId", "CorrespondenceId", "AttachmentId", "PageNo", "Text", "Tsv", "Classification", "UpdatedAtUtc")
            SELECT gen_random_uuid(), 'tenant-bench', gen_random_uuid(), gen_random_uuid(), 1,
              (ARRAY['مراسلة','تقرير','بيان','خطاب','طلب','محضر','عقد','مذكرة','استفسار','اعتماد'])[1 + (i % 10)]
              || ' رقم ' || i || ' بتاريخ ' || (i % 28) || '/' || (1 + i % 12) || '/2026 '
              || (ARRAY['إلى القسم المالي','إلى إدارة الموارد البشرية','إلى الدائرة القانونية','إلى مركز الخدمة'])[1 + (i % 4)]
              || ' حول ' || (ARRAY['المبالغ المستحقة','رواتب الموظفين','عقود التوريد','طلبات الشراء','المستحقات المالي'])[1 + ((i * 7) % 5)]
              || ' اعتمده ' || (ARRAY['المدير العام','رئيس القسم','وكيل الشؤون','مدير الإدارة'])[1 + (i % 4)],
              to_tsvector('simple', workflow_mgr.normalize_arabic(
              (ARRAY['مراسلة','تقرير','بيان','خطاب','طلب','محضر','عقد','مذكرة','استفسار','اعتماد'])[1 + (i % 10)]
              || ' رقم ' || i || ' بتاريخ ' || (i % 28) || '/' || (1 + i % 12) || '/2026 '
              || (ARRAY['إلى القسم المالي','إلى إدارة الموارد البشرية','إلى الدائرة القانونية','إلى مركز الخدمة'])[1 + (i % 4)]
              || ' حول ' || (ARRAY['المبالغ المستحقة','رواتب الموظفين','عقود التوريد','طلبات الشراء','المستحقات المالي'])[1 + ((i * 7) % 5)]
              || ' اعتمده ' || (ARRAY['المدير العام','رئيس القسم','وكيل الشؤون','مدير الإدارة'])[1 + (i % 4)])),
              'Normal', now()
            FROM generate_series(1, @pages) AS i
            ON CONFLICT DO NOTHING;
            """,
            new Npgsql.NpgsqlParameter("pages", pages));

        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO workflow_mgr.correspondences
              ("Id", "TenantId", "HolderUserId", "CreatedByUserId", "Type", "State", "Classification", "Subject", "Body", "DraftPlaceholder", "RefNumber", "IsHidden", "CreatedAtUtc", "UpdatedAtUtc", "Version")
            SELECT i."CorrespondenceId", i."TenantId", 'user-1', 'user-1', 'incoming', 'InProgress', 'Normal', 'مراسلة', 'body', i."AttachmentId", 'DGS/1/2026/' || i."AttachmentId"::text, false, now(), now(), 1
            FROM workflow_mgr.ocr_search_index i
            WHERE i."TenantId" = 'tenant-bench'
            ON CONFLICT DO NOTHING;
            """);

        await context.Database.ExecuteSqlRawAsync("ANALYZE workflow_mgr.ocr_search_index;");
    }
}
