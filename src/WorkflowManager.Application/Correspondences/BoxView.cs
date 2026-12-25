using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// One box of the caller, with the number of items it holds.
/// </summary>
/// <remarks>
/// The names of the properties are the ones of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// </remarks>
public sealed record BoxView(string Id, string Name, string NameAr, int Count)
{
    /// <summary>
    /// The box as the view of the application carries it.
    /// </summary>
    public static BoxView Of(CorrespondenceBox box, int count) =>
        new(box.ToWire(), box.ToName(), box.ToNameAr(), count);
}
