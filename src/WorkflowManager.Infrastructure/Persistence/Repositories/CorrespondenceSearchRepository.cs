using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using static WorkflowManager.Infrastructure.Persistence.Repositories.SqlParameters;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Searches the clean text of the OCR of the documents of the CMS.
/// </summary>
/// <remarks>
/// The search runs over the index of the platform, which holds the searchable vector of
/// the text of every page beside the level of sensitivity of the row. The words of the
/// query are folded the way Arabic is folded before they are compared, so a word that is
/// written one way is found when it is looked for another — the folding is the work of
/// the database (<c>workflow_mgr.normalize_arabic</c>), and it is the same folding on
/// both sides of the comparison, so the two cannot drift apart.
/// <para>
/// The words are matched two ways: the vector of the row carries the words of the page,
/// and the trigram of the text carries the words that the vector does not — a word that
/// was written with a letter that the OCR read wrongly is still found, because the
/// trigram of the text and the trigram of the word have enough in common. A hit is a
/// row that one of the two ways found, and the two ways are read in parallel by the
/// database.
/// </para>
/// <para>
/// The level of sensitivity of the row is read with the answer: a row of a
/// <c>Secret</c> or of a <c>Restricted</c> page is left out of the answer, unless the
/// caller is cleared and asks for it on this call (§4.5). The items of another holder
/// are left out too: the search covers the documents of the boxes of the caller.
/// </para>
/// </remarks>
public sealed class CorrespondenceSearchRepository(WorkflowManagerDbContext context)
    : ICorrespondenceSearchRepository
{
    /// <summary>
    /// The largest number of words the trigram half of the search looks for.
    /// </summary>
    /// <remarks>
    /// A query of many words is a query of many conditions, and every condition of the
    /// trigram half is a scan of the index. The words beyond this number are looked for
    /// by the vector half alone, which needs no scan of its own.
    /// </remarks>
    private const int MaxTrigramWords = 8;

    /// <summary>
    /// The shortest word the trigram half of the search looks for.
    /// </summary>
    /// <remarks>
    /// The trigram of a word of less than three characters is empty, so the trigram of
    /// such a word is the trigram of every text — and a search that matched every page
    /// would find nothing at all. The vector half still looks for the word.
    /// </remarks>
    private const int MinTrigramWordLength = 3;

    public async Task<CorrespondenceSearchPage> SearchAsync(
        CorrespondenceSearchQuery query,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);

        if (string.IsNullOrWhiteSpace(query.Words))
        {
            // A query of nothing finds nothing: a search that reads every row of the
            // index to answer a question that carries no word is a search that answers
            // every question.
            return new CorrespondenceSearchPage([], 0);
        }

        // The words of the query are folded by the database, by the same function that
        // folded the text of the index. The folding is done once, and the folded words
        // are the parameters of the statement — a word that is folded inside the
        // statement would be an expression, and an expression on the side of the
        // operator is not a value the index of the trigram can be used for.
        var folded = await FoldAsync(query.Words.Trim(), cancellationToken);

        var trigramWords = TrigramWordsOf(folded);

        var total = await CountAsync(query, folded, trigramWords, cancellationToken);

        var rows = await RunAsync(
            query,
            folded,
            trigramWords,
            page,
            cancellationToken);

        var hits = rows
            .Select(row => new CorrespondenceSearchHit(
                row.CorrespondenceId,
                row.ReferenceNumber,
                row.Subject,
                ReadClassification(row.Classification),
                row.AttachmentId,
                row.PageNo,
                row.Snippet ?? string.Empty))
            .ToArray();

        return new CorrespondenceSearchPage(hits, total);
    }

    /// <summary>
    /// The number of hits the search holds.
    /// </summary>
    /// <remarks>
    /// The count is a statement of its own: the page of hits and the number of hits are
    /// two facts, and a page that carried the number of the hits inside it would read
    /// the whole index twice.
    /// </remarks>
    private async Task<int> CountAsync(
        CorrespondenceSearchQuery query,
        string words,
        IReadOnlyList<string> trigramWords,
        CancellationToken cancellationToken)
    {
        var statement = BuildStatement(query, words, trigramWords);

        var sql =
            $$"""
              SELECT COUNT(*)::int AS "Value"
              {{statement.From}}
              """;

        var rows = await context.Database
            .SqlQueryRaw<CountRow>(sql, statement.Parameters.Values)
            .ToListAsync(cancellationToken);

        return rows.Count == 0 ? 0 : rows[0].Value;
    }

    /// <summary>
    /// Folds the words of the query the way the database folds the text of the index.
    /// </summary>
    /// <remarks>
    /// The folding is the work of one function of the database, and the two sides of the
    /// comparison use it: a second implementation — one in the code of the platform —
    /// would be a second truth, and the two would eventually answer differently for the
    /// same word.
    /// </remarks>
    private async Task<string> FoldAsync(string words, CancellationToken cancellationToken)
    {
        var rows = await context.Database
            .SqlQueryRaw<string>(
                """
                SELECT workflow_mgr.normalize_arabic({0}) AS "Value"
                """,
                words)
            .ToListAsync(cancellationToken);

        return rows.Count == 0 ? words : rows[0];
    }

    /// <summary>
    /// Runs the statement of the search over the index.
    /// </summary>
    /// <remarks>
    /// The statement is built as a text and its values travel as parameters: the words
    /// of the query are the data of the caller, and they never become a part of the
    /// statement.
    /// </remarks>
    private async Task<List<SearchRow>> RunAsync(
        CorrespondenceSearchQuery query,
        string words,
        IReadOnlyList<string> trigramWords,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var statement = BuildStatement(query, words, trigramWords);

        var limitClause =
            $" LIMIT {Placeholder(statement.Parameters.Add(page.PageSize))}" +
            $" OFFSET {Placeholder(statement.Parameters.Add(page.Offset))}";

        var sql =
            $$"""
              SELECT
                  c."Id" AS "CorrespondenceId",
                  COALESCE(c."RefNumber", c."DraftPlaceholder"::text) AS "ReferenceNumber",
                  c."Subject" AS "Subject",
                  c."Classification" AS "Classification",
                  i."AttachmentId" AS "AttachmentId",
                  i."PageNo" AS "PageNo",
                  ts_headline(
                      'simple',
                      i."Text",
                      plainto_tsquery('simple', {{Placeholder(statement.WordsIndex)}}),
                      'MaxFragments=1, MaxWords=30, MinWords=10, StartSel=<, StopSel=>'
                  ) AS "Snippet"
              {{statement.From}}
              ORDER BY c."UpdatedAtUtc" DESC, i."PageNo" ASC
              {{limitClause}}
              """;

        return await context.Database
            .SqlQueryRaw<SearchRow>(sql, statement.Parameters.Values)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Builds the part of the statement that the count and the page of hits share: the
    /// tables, the scope of the caller and the clause that matches the words.
    /// </summary>
    /// <remarks>
    /// The two statements are one search, and the rules of the search are written down
    /// once: a count that holds more rows than the page is a count that lies.
    /// </remarks>
    private static SearchStatement BuildStatement(
        CorrespondenceSearchQuery query,
        string words,
        IReadOnlyList<string> trigramWords)
    {
        var parameters = new SqlParameters();

        var tenantIndex = parameters.Add(query.TenantId);
        var wordsIndex = parameters.Add(words);

        var levelIndices = query.AllowedLevels
            .Select(level => parameters.Add(level.ToWire()))
            .ToArray();

        var stateIndex = query.State is null
            ? -1
            : parameters.Add(query.State.Value.ToWire());

        var trigramIndices = trigramWords
            .Select(word => parameters.Add(word))
            .ToArray();

        var scope = CorrespondenceScopeSql.Build(
            tenantIndex,
            query.UserId,
            // A search covers every box of the caller but the hidden one: an item the
            // caller hid is out of the reach of a search.
            query.Box is null
                ? CorrespondenceBoxRules.Searchable()
                : CorrespondenceBoxRules.Of((CorrespondenceBox?)query.Box.Value),
            parameters);
        var levels = levelIndices.Length == 0
            ? "NULL"
            : string.Join(", ", levelIndices.Select(Placeholder));

        var stateClause = stateIndex < 0
            ? string.Empty
            : $$""" AND c."State" = {{Placeholder(stateIndex)}} """;

        // The words of the query are matched two ways, and a hit is a row that one of the
        // two ways found: the vector of the row holds the words of the page, and the
        // trigram of the text holds the words that the OCR read wrongly. The trigram
        // half needs a word of three characters at least, and every word of the query
        // has to be found for the half to hold.
        var matchClause = BuildMatchClause(wordsIndex, trigramIndices);

        var from =
            $$"""
              FROM workflow_mgr.ocr_search_index i
              INNER JOIN workflow_mgr.correspondences c
                  ON c."Id" = i."CorrespondenceId"
                 AND c."TenantId" = i."TenantId"
              WHERE i."TenantId" = {{Placeholder(tenantIndex)}}
                AND c."Classification" IN ({{levels}})
                AND i."Classification" IN ({{levels}})
                AND {{scope}}
                {{stateClause}}
                AND (
                     {{matchClause}}
                    )
              """;

        return new SearchStatement(from, parameters, wordsIndex);
    }

    /// <summary>
    /// The clause that matches the words of the query against the rows of the index.
    /// </summary>
    /// <remarks>
    /// The clause has two halves, and a hit is a row that one of them found: the vector
    /// of the row holds the words of the page, and the trigram of the text holds the
    /// words that the OCR read wrongly. Every word of the trigram half has to be found
    /// for that half to hold.
    /// </remarks>
    /// <param name="wordsIndex">The placeholder of the folded words of the query.</param>
    /// <param name="trigramIndices">The placeholders of the words of the trigram half.</param>
    private static string BuildMatchClause(int wordsIndex, IReadOnlyList<int> trigramIndices)
    {
        var vectorHalf = $$"""
            i."Tsv" @@ plainto_tsquery('simple', {{Placeholder(wordsIndex)}})
            """;

        if (trigramIndices.Count == 0)
        {
            return vectorHalf;
        }

        var trigramHalf = string.Join(
            " AND ",
            trigramIndices.Select(index =>
                $$"""
                  i."FoldedText" OPERATOR(workflow_mgr.%>) {{Placeholder(index)}}
                  """));

        return $"{vectorHalf}\n OR ({trigramHalf})";
    }

    /// <summary>
    /// The words of the query the trigram half of the search looks for.
    /// </summary>
    /// <remarks>
    /// The words are the ones the caller wrote, cut at the spaces and at the punctuation.
    /// The folding of the query happened in the database, so the word that is cut here is
    /// the folded word — and it is folded the same way as the text of the index.
    /// </remarks>
    private static IReadOnlyList<string> TrigramWordsOf(string words) =>
        words
            .Split([' ', '\t', '\r', '\n', ',', '.', ';', ':', '!', '?', '"', '\'', '(', ')', '[', ']', '{', '}'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(word => word.Length >= MinTrigramWordLength)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxTrigramWords)
            .ToArray();

    /// <summary>
    /// Reads the level of sensitivity of a row out of the name the column carries.
    /// </summary>
    private static CorrespondenceClassification ReadClassification(string value) =>
        CorrespondenceClassifications.TryParse(value, out var classification)
            ? classification
            : CorrespondenceClassification.Normal;

    /// <summary>One row of the answer of the search.</summary>
    public sealed class SearchRow
    {
        public Guid CorrespondenceId { get; set; }

        public string? ReferenceNumber { get; set; }

        public string Subject { get; set; } = string.Empty;

        public string Classification { get; set; } = string.Empty;

        public Guid AttachmentId { get; set; }

        public int PageNo { get; set; }

        public string? Snippet { get; set; }
    }

    /// <summary>The number of the hits of the search.</summary>
    private sealed class CountRow
    {
        public int Value { get; set; }
    }

    /// <summary>
    /// The part of the statement that the count and the page of hits share.
    /// </summary>
    /// <param name="From">The tables, the scope of the caller and the matching clause.</param>
    /// <param name="Parameters">The parameters of the statement.</param>
    /// <param name="WordsIndex">The placeholder of the folded words of the query.</param>
    private sealed record SearchStatement(
        string From,
        SqlParameters Parameters,
        int WordsIndex);
}
