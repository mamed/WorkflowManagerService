namespace WorkflowManager.Client.Contracts.Common;

/// <summary>
/// The error body the service returns. The same shape for every failure, so a client can
/// read the reason without knowing which call it made.
/// </summary>
public sealed record ApiError
{
    public string Code { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    /// <summary>The field the problem is about, when it is about one field.</summary>
    public string? Target { get; init; }

    public string CorrelationId { get; init; } = string.Empty;

    public IReadOnlyList<ApiErrorDetail> Details { get; init; } = [];
}

public sealed record ApiErrorDetail(string Field, string Message);
