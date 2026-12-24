namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// The shape of the deployment the platform runs in.
/// </summary>
/// <remarks>
/// The platform is deployed in more than one shape, and the shapes do not talk to the
/// same services. The deployment says which shape it is, and the host reads it once, at
/// the start, and wires itself accordingly.
/// </remarks>
public enum DeploymentProfile
{
    /// <summary>
    /// The platform on its own: it asks the AI Manager for the evaluations of a step, it
    /// shows the dashboard of the scheduler and it brings its own schema up.
    /// </summary>
    Platform = 0,

    /// <summary>
    /// The platform as the extended Platform 1 of the Correspondence Management System.
    /// </summary>
    /// <remarks>
    /// The deployment of the CMS talks to the platform with its own principal and reaches
    /// it through a proxy that allows only the routes of the CMS. Three things are
    /// therefore not the business of this deployment:
    /// <list type="bullet">
    /// <item>
    /// the AI Manager: the CMS asks it for itself, over its own signed contract, and the
    /// platform must not call out to it - the legacy client of the platform posts to
    /// <c>api/v1/evaluations</c> with a key of its own, and that is a second, unsigned
    /// path out of the platform;
    /// </item>
    /// <item>
    /// the dashboard of the scheduler: it shows the jobs of every tenant, and it is not
    /// a route of the CMS;
    /// </item>
    /// <item>
    /// the schema: the runtime of this deployment may not create anything, so the schema
    /// is brought up by a run of the migrator and not by the service itself.
    /// </item>
    /// </list>
    /// </remarks>
    Cms = 1,
}

/// <summary>
/// Reads the profile of the deployment out of the configuration.
/// </summary>
public static class DeploymentProfileReader
{
    /// <summary>The key the profile is named in.</summary>
    public const string ProfileKey = "Deployment:Profile";

    /// <summary>
    /// The profile of the deployment. A deployment that names none is the platform on its
    /// own.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The deployment names a profile the host does not know. A typo in the name of a
    /// profile would otherwise leave the deployment with the wiring of another one.
    /// </exception>
    public static DeploymentProfile Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var name = configuration[ProfileKey];

        if (string.IsNullOrWhiteSpace(name))
        {
            return DeploymentProfile.Platform;
        }

        if (Enum.TryParse<DeploymentProfile>(name, ignoreCase: true, out var profile))
        {
            return profile;
        }

        throw new InvalidOperationException(
            $"The deployment profile '{name}' is not one the platform knows. Use " +
            $"'{nameof(DeploymentProfile.Platform)}' or '{nameof(DeploymentProfile.Cms)}' in " +
            $"'{ProfileKey}'.");
    }
}
