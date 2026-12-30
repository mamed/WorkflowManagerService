using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Reads the dashboard of the caller: the number of the items of every box and the
/// charts of the last period.
/// </summary>
/// <remarks>
/// The counts are the counts of the caller: an item of a level the caller may not see is
/// not counted, unless the caller is cleared and asks for it on this call (§4.5).
/// <para>
/// The charts are read from the facts the platform holds: the number of the items that
/// were **created** on a day, and the number of the items that **left the office** on it.
/// </para>
/// </remarks>
public sealed record GetCorrespondenceDashboardRequest
    : IRequest<GetCorrespondenceDashboardResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller whose dashboard is read.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The length of the period of the charts, in days.</summary>
    public int Days { get; init; } = DefaultDays;

    /// <summary>
    /// Whether the caller asks for the items of a level they may not see by default.
    /// </summary>
    /// <remarks>
    /// The ask is only answered when the caller is cleared: the clearance is a permission
    /// of the platform, and the request is audited either way.
    /// </remarks>
    public bool IncludeRestricted { get; init; }

    public string Action => "correspondence.dashboard_read";

    public string ResourceType => "Correspondence";

    /// <summary>The dashboard is not a resource of its own: it reads the items of the caller.</summary>
    public string ResourceId => "dashboard";

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request asked for, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says the length of the period and whether the ask was made. It says
    /// nothing about the items themselves: the subject and the body are forbidden in the
    /// trail.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["days"] = Days.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["include_restricted"] = IncludeRestricted ? "true" : "false",
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (Days < MinDays || Days > MaxDays)
        {
            yield return new ValidationFailure(
                nameof(Days),
                $"The length of the period of the charts is between {MinDays} and {MaxDays} days.");
        }
    }

    /// <summary>The length of the period of the charts when the caller names none.</summary>
    public const int DefaultDays = 30;

    /// <summary>The shortest period the charts may cover.</summary>
    public const int MinDays = 1;

    /// <summary>The longest period the charts may cover.</summary>
    public const int MaxDays = 365;
}

/// <summary>The dashboard of the caller.</summary>
public sealed record GetCorrespondenceDashboardResponse(
    IReadOnlyList<CorrespondenceBoxCount> Counts,
    IReadOnlyList<CorrespondenceChart> Charts);

/// <summary>
/// Reads the dashboard of the caller.
/// </summary>
public sealed class GetCorrespondenceDashboardHandler(
    ICorrespondenceRepository repository,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<GetCorrespondenceDashboardRequest, GetCorrespondenceDashboardResponse>
{
    /// <summary>The name of the chart of the items that were created.</summary>
    private const string CreatedChart = "created";

    /// <summary>The name of the chart of the items that left the office.</summary>
    private const string SentChart = "sent";

    public async Task<GetCorrespondenceDashboardResponse> HandleAsync(
        GetCorrespondenceDashboardRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.IncludeRestricted)
        {
            await EnsureClearedAsync(request, cancellationToken);
        }

        var counts = new List<CorrespondenceBoxCount>();

        foreach (var box in CorrespondenceBoxes.All)
        {
            var count = await repository.CountInBoxAsync(
                new CorrespondenceBoxFilter(
                    request.TenantId,
                    request.UserId,
                    box,
                    request.IncludeRestricted),
                cancellationToken);

            counts.Add(new CorrespondenceBoxCount(box.ToWire(), count));
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var firstDay = today.AddDays(-(request.Days - 1));

        var days = await repository.CountDaysAsync(
            new CorrespondenceDashboardFilter(
                request.TenantId,
                request.UserId,
                request.IncludeRestricted),
            firstDay,
            today.AddDays(1),
            cancellationToken);

        var charts = new[]
        {
            ChartOf(CreatedChart, days, firstDay, request.Days, day => day.Created),
            ChartOf(SentChart, days, firstDay, request.Days, day => day.Sent),
        };

        return new GetCorrespondenceDashboardResponse(counts, charts);
    }

    /// <summary>
    /// One chart of the dashboard: one point per day of the period.
    /// </summary>
    /// <remarks>
    /// The days of the period that hold nothing are points of value zero: a chart that
    /// left the empty days out would draw a line over the days it holds and would read
    /// as a different period.
    /// </remarks>
    private static CorrespondenceChart ChartOf(
        string name,
        IReadOnlyList<CorrespondenceDayCount> days,
        DateOnly firstDay,
        int length,
        Func<CorrespondenceDayCount, int> valueOf)
    {
        var points = new List<CorrespondenceChartPoint>(length);

        for (var offset = 0; offset < length; offset++)
        {
            var day = firstDay.AddDays(offset);
            var day2 = days.FirstOrDefault(count => count.Day == day);

            points.Add(new CorrespondenceChartPoint(day, day2 is null ? 0 : valueOf(day2)));
        }

        return new CorrespondenceChart(name, points);
    }

    /// <summary>
    /// Makes sure the caller is cleared before the items of a level they may not see by
    /// default are counted.
    /// </summary>
    /// <remarks>
    /// The refusal says that the permission was denied and nothing else: the caller must
    /// not learn whether such an item exists.
    /// </remarks>
    private async Task EnsureClearedAsync(
        GetCorrespondenceDashboardRequest request,
        CancellationToken cancellationToken)
    {
        var decision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = request.UserId,
                TenantId = request.TenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = "Correspondence",
                ResourceId = "dashboard",
            },
            cancellationToken);

        if (!decision.IsAllowed)
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowCorrespondenceReadRestricted.Value,
                "Correspondence",
                "dashboard");
        }
    }
}
