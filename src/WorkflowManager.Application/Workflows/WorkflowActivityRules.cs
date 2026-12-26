using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// The rules of the activities of a definition, as the requests carry them.
/// </summary>
/// <remarks>
/// The rule itself lives in the domain (<see cref="WorkflowActivity.RefusalOf"/>): the
/// layer that writes a request reads it, and it does not hold a second copy of it. What
/// this layer adds is the **name of the field** that failed, so the caller reads which
/// activity of the list was the problem.
/// <para>
/// The rule of the catalogue is a rule of the domain too
/// (<see cref="WorkflowActivityCatalogue"/>): a type that is not one of them is refused
/// there, and it is refused by name.
/// </para>
/// </remarks>
internal static class WorkflowActivityRules
{
    /// <summary>
    /// The failures of the activities of a request, and none when they are all good.
    /// </summary>
    /// <param name="activities">The activities the request carries.</param>
    public static IEnumerable<ValidationFailure> FailuresOf(IReadOnlyList<WorkflowActivitySpec>? activities)
    {
        if (activities is null)
        {
            yield break;
        }

        for (var index = 0; index < activities.Count; index++)
        {
            var activity = activities[index];

            // A list that carries nothing where an activity should be is a list that
            // cannot be read, and it is refused and not carried into the domain.
            if (activity is null)
            {
                yield return new ValidationFailure(
                    $"activities[{index}]",
                    "An activity is required.");
                continue;
            }

            var refusal = WorkflowActivity.RefusalOf(activity.Type, activity.Name);

            if (refusal is not null)
            {
                yield return new ValidationFailure($"activities[{index}]", refusal);
            }
        }
    }
}
