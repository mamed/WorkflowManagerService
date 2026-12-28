namespace WorkflowManager.Core.GraphSpecs;

/// <summary>
/// The refusals of the group of the GraphSpec templates: the states that forbid what the
/// caller asks for.
/// </summary>
/// <remarks>
/// The exceptions of the domain carry no HTTP and no vocabulary of the wire: the
/// boundary of the platform turns them into an answer.
/// </remarks>
public sealed class GraphSpecContentChangedException : Exception
{
    /// <summary>The hash the caller sent.</summary>
    public string ExpectedSha256 { get; }

    /// <summary>The hash the template carries now.</summary>
    public string ActualSha256 { get; }

    /// <summary>Creates the refusal.</summary>
    public GraphSpecContentChangedException(string expectedSha256, string actualSha256)
        : base("The content of the template moved since it was read.")
    {
        ExpectedSha256 = expectedSha256;
        ActualSha256 = actualSha256;
    }
}

/// <summary>
/// The approver of a version is its author: the four eyes of the baseline (D6).
/// </summary>
/// <remarks>
/// The rule is unconditional: no role of the tenant walks around it.
/// </remarks>
public sealed class GraphSpecFourEyesException : Exception
{
    /// <summary>The identity of the author of the version.</summary>
    public string AuthorUserId { get; }

    /// <summary>Creates the refusal.</summary>
    public GraphSpecFourEyesException(string authorUserId)
        : base("The approver of a version may not be its author.")
    {
        AuthorUserId = authorUserId;
    }
}

/// <summary>
/// The version is not in the review: it was never sent to it, or it was decided already.
/// </summary>
public sealed class GraphSpecNotInReviewException : Exception
{
    /// <summary>The state the version is in.</summary>
    public GraphSpecTemplateStatus Status { get; }

    /// <summary>Creates the refusal.</summary>
    public GraphSpecNotInReviewException(GraphSpecTemplateStatus status)
        : base("Only a version that is in the review may be decided.")
    {
        Status = status;
    }
}

/// <summary>
/// The reason of a refusal is missing or too long: the reason is the one thing the
/// author has to read.
/// </summary>
public sealed class GraphSpecRefusalReasonRefusedException : Exception
{
    /// <summary>Creates the refusal.</summary>
    public GraphSpecRefusalReasonRefusedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The name of a template is not a name of the catalogue: a template outside the
/// catalogue is a template no run may ever walk.
/// </summary>
public sealed class GraphSpecNameRefusedException : Exception
{
    /// <summary>The name that was refused.</summary>
    public string Name { get; }

    /// <summary>Creates the refusal.</summary>
    public GraphSpecNameRefusedException(string message, string name)
        : base(message)
    {
        Name = name;
    }
}

/// <summary>
/// The definition of a template is empty or too long: a template without a definition is
/// not a template, and a definition that is bigger than the payload of a run is a
/// definition that no run may carry.
/// </summary>
public sealed class GraphSpecDefinitionRefusedException : Exception
{
    /// <summary>Creates the refusal.</summary>
    public GraphSpecDefinitionRefusedException(string message)
        : base(message)
    {
    }
}
