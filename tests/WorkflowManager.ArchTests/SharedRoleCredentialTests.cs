using System.Text.RegularExpressions;

namespace WorkflowManager.ArchTests;

/// <summary>
/// The suite of the tests may not change the password of a role.
/// </summary>
/// <remarks>
/// A role in PostgreSQL belongs to the **cluster** and not to a database, and every
/// deployment of that cluster opens the connection of the sink of the diagnostic logs
/// with the credential the deployment chose. A suite that changes the password of the
/// role of the logs silences the trail of every deployment of the cluster: the
/// deployment keeps answering, its health stays healthy, and its trail stops growing -
/// the failure of the sink is a line on the error stream of the container, and nobody
/// reads it.
/// <para>
/// A role of the tests is a role the suite creates and drops, and its password is its
/// own business. The rule is about the roles of a **deployment**: the suite may not
/// change the credential of a role it did not create.
/// </para>
/// <para>
/// This is a rule about the **sources** of the suite and not about its runtime: the
/// statement that changes a credential is a statement of the sources, and the sources
/// are where it is proved and where it is prevented.
/// </para>
/// </remarks>
public class SharedRoleCredentialTests
{
    /// <summary>
    /// The shape of a statement that changes the password of a role.
    /// </summary>
    private const string PasswordOfARole = @"ALTER\s+ROLE\b[^;]*\bPASSWORD\b";

    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Fact]
    public void The_test_suite_never_changes_the_password_of_a_role()
    {
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(
                     Path.Combine(RepositoryRoot, "tests"),
                     "*.cs",
                     SearchOption.AllDirectories))
        {
            if (IsBuildOutput(file))
            {
                continue;
            }

            var source = File.ReadAllText(file);

            foreach (Match match in Regex.Matches(source, PasswordOfARole, RegexOptions.IgnoreCase))
            {
                offenders.Add(
                    $"{Path.GetRelativePath(RepositoryRoot, file)}: {match.Value.Trim()}");
            }
        }

        Assert.True(
            offenders.Count == 0,
            "The suite may not change the password of a role: a role belongs to the cluster, " +
            "and a deployment that shares the cluster opens its connection with the credential " +
            "the deployment chose. The sources that do it: " + string.Join(" | ", offenders));
    }

    /// <summary>
    /// A file of a build is a copy of a source and not a source: the sources of the
    /// repository are read once, and the copies of the build are not read at all.
    /// </summary>
    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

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
