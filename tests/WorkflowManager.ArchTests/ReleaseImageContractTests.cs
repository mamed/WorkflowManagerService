using System.Text.RegularExpressions;

namespace WorkflowManager.ArchTests;

/// <summary>
/// The release of this platform is an **image**, and the files that publish it
/// and the files that run it have to say the **same** thing.
///
/// A release of this platform is a tag, and an image is the way a tag travels: the
/// workflow publishes the images under the name of the owner of the repository, and the
/// override of the compose stack runs the images under that same name. Two files that
/// name two different images are two files that describe two releases, and the one of
/// them that is wrong is the one a deployment reads.
/// </summary>
/// <remarks>
/// These are the rules of the **files** of the release and not of the code of the
/// platform: the image of the API, the image of the portal, the runner that builds them
/// and the name of a release. A change of any of them is a change of the release, and it
/// has to be proved here, where the change is written down.
/// </remarks>
public class ReleaseImageContractTests
{
    private const string ApiImage = "ghcr.io/mamed/workflow-manager";
    private const string UiImage = "ghcr.io/mamed/workflow-manager-ui";
    private const string ReleaseNamePattern = "^v[0-9]+\\.[0-9]+(\\.[0-9]+)?$";
    private const string ReleaseNumberPattern = "^[0-9]+\\.[0-9]+(\\.[0-9]+)?$";

    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Fact]
    public void The_workflow_publishes_the_two_images_of_the_platform()
    {
        var workflow = ReadFile(".github/workflows/publish.yml");

        // Both images are published: a release of only one of them is a release that a
        // deployment cannot run.
        Assert.Contains($"{ApiImage}:sha-", workflow, StringComparison.Ordinal);
        Assert.Contains($"{UiImage}:sha-", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void The_workflow_runs_on_the_self_hosted_runner_of_the_house()
    {
        var workflow = ReadFile(".github/workflows/publish.yml");

        // The house never uses a runner of GitHub: the policy of the repository forbids
        // it, and the runner of the house is the daemon that builds the images.
        Assert.Contains("runs-on: [self-hosted, Linux, X64, workflow-manager]", workflow, StringComparison.Ordinal);
        Assert.DoesNotContain("ubuntu-latest", workflow, StringComparison.Ordinal);
        Assert.DoesNotContain("ubuntu-24.04", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void The_name_of_a_release_of_the_platform_is_a_tag_of_the_house()
    {
        var workflow = ReadFile(".github/workflows/publish.yml");

        // The tree of the platform carries no version string of its own: a release is
        // named by an annotated tag, and the name of the image of the release is that
        // name and no other.
        Assert.Contains("git describe --exact-match --tags HEAD", workflow, StringComparison.Ordinal);
        Assert.Contains(ReleaseNamePattern, workflow, StringComparison.Ordinal);
    }
    [Fact]
    public void The_probe_pulls_the_images_that_were_published_by_their_digest()
    {
        var workflow = ReadFile(".github/workflows/publish.yml");

        // A probe that pulls an image by its tag proves that the tag works, and a tag
        // may move. The digest is the address of an image.
        Assert.Contains("@${{ needs.publish.outputs.api_digest }}", workflow, StringComparison.Ordinal);
        Assert.Contains("@${{ needs.publish.outputs.ui_digest }}", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void The_override_runs_the_images_that_the_workflow_publishes()
    {
        var override_ = ReadFile("docker-compose.image.yml");

        Assert.Contains($"{ApiImage}:0", override_, StringComparison.Ordinal);
        Assert.Contains($"{UiImage}:0", override_, StringComparison.Ordinal);
    }

    [Fact]
    public void The_override_runs_the_api_and_the_portal_of_the_same_release()
    {
        var override_ = ReadFile("docker-compose.image.yml");

        // The API and the portal are two images, and the name of a release is the name of
        // both of them: the default of each carries the same release.
        var defaults = Regex.Matches(override_, @"\$\{[A-Z_]+:-([^}]+)\}")
            .Select(match => match.Groups[1].Value)
            .ToArray();

        // One default per program of the stack that carries the application: the run
        // that brings the schema up, the API and the portal.
        Assert.Equal(3, defaults.Length);
        var releases = defaults
            .Select(image => image[(image.LastIndexOf(':') + 1)..])
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        Assert.Single(releases);
        Assert.Matches(ReleaseNumberPattern, releases[0]);
    }

    [Fact]
    public void The_number_of_the_image_of_a_release_is_the_number_of_the_release()
    {
        var workflow = ReadFile(".github/workflows/publish.yml");

        // The tag of a release of this platform is `v<major>.<minor>[.<patch>]` and the
        // image of that release carries the number alone: the image that the registry
        // holds of the release of the day and the tag of that release name the same
        // release, and a deployment that names one of them means the same image.
        Assert.Contains("version=\"${release#v}\"", workflow, StringComparison.Ordinal);
        Assert.Contains("ghcr.io/mamed/workflow-manager:${version}", workflow, StringComparison.Ordinal);
        Assert.Contains("ghcr.io/mamed/workflow-manager-ui:${version}", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void The_override_runs_the_images_and_builds_nothing()
    {
        var override_ = ReadFile("docker-compose.image.yml");

        // Without the reset of the build, compose would build the image from the source
        // and tag it under the name of the published image: the image that runs would not
        // be the image that was published.
        Assert.Equal(3, Regex.Matches(override_, @"build: !reset null").Count);

        foreach (var service in new[] { "migrate:", "api:", "ui:" })
        {
            Assert.Contains(service, override_, StringComparison.Ordinal);
        }
    }

    private static string ReadFile(string relativePath)
    {
        var path = Path.Combine(RepositoryRoot, relativePath);
        Assert.True(File.Exists(path), $"The file of the release is not there: {path}");
        return File.ReadAllText(path);
    }

    /// <summary>
    /// The root of the repository, found by walking up from the directory of the test
    /// until the solution of the platform is there.
    /// </summary>
    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "WorkflowManager.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "The root of the repository was not found from " + AppContext.BaseDirectory);
    }
}
