namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// The dashboard of the caller: the number of the items of every box and the charts of
/// the last period.
/// </summary>
/// <remarks>
/// The counts are the counts of the caller: an item of a level the caller may not see is
/// not counted, so the count of a box never changes because of the level of an item
/// (§4.5).
/// </remarks>
public sealed record CorrespondenceDashboard(
    IReadOnlyList<CorrespondenceBoxCount> Counts,
    IReadOnlyList<CorrespondenceChart> Charts);

/// <summary>
/// The caller whose dashboard is read.
/// </summary>
/// <remarks>
/// The filter carries the tenant and the caller, because the dashboard belongs to a
/// caller and not to a table: the items of another tenant and the items of another
/// caller are in none of its counts.
/// </remarks>
/// <param name="TenantId">The tenant the caller belongs to.</param>
/// <param name="UserId">The caller whose dashboard is read.</param>
/// <param name="IncludeRestricted">
/// Whether the caller is cleared and asks for the items of a level they may not see by
/// default.
/// </param>
public sealed record CorrespondenceDashboardFilter(
    string TenantId,
    string UserId,
    bool IncludeRestricted)
{
    /// <summary>
    /// The levels of the items the caller may see in this call.
    /// </summary>
    /// <remarks>
    /// The rule of the total order (§4.5): a <c>Secret</c> or a <c>Restricted</c> item is
    /// not counted unless the caller is cleared and asks for it on this call. The rule
    /// lives in <see cref="CorrespondenceLevelRules"/> and in no other place.
    /// </remarks>
    public IReadOnlyList<CorrespondenceClassification> AllowedLevels =>
        CorrespondenceLevelRules.AllowedLevels(IncludeRestricted);
}

/// <summary>The number of the items of one box of the caller.</summary>
/// <param name="BoxId">The name of the box, as the contract of the CMS carries it.</param>
/// <param name="Count">The number of the items of the box the caller may see.</param>
public sealed record CorrespondenceBoxCount(string BoxId, int Count);

/// <summary>One point of a chart: a day and the number that belongs to it.</summary>
/// <param name="Day">The day the point stands for.</param>
/// <param name="Value">The number of the day.</param>
public sealed record CorrespondenceChartPoint(DateOnly Day, int Value);

/// <summary>One chart of the dashboard: a series of points over the days.</summary>
/// <param name="Name">The name of the series, as the contract of the CMS carries it.</param>
/// <param name="Points">The points of the series, one per day of the period.</param>
public sealed record CorrespondenceChart(string Name, IReadOnlyList<CorrespondenceChartPoint> Points);

/// <summary>
/// The number of the items of the caller on one day.
/// </summary>
/// <remarks>
/// The two numbers are the two facts the platform holds about a day: the items that were
/// **created** on it, and the items that **left** the office on it. The day of the last
/// change of an item that was sent is the day it was sent, because a sent item is not
/// worked on afterwards.
/// </remarks>
/// <param name="Day">The day.</param>
/// <param name="Created">The number of the items that were created on the day.</param>
/// <param name="Sent">The number of the items that were sent or dispatched on the day.</param>
public sealed record CorrespondenceDayCount(DateOnly Day, int Created, int Sent);
