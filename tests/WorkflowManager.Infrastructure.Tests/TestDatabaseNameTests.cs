namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The name of the database of the suite.
/// </summary>
/// <remarks>
/// The tables of the platform are emptied before every test, so two runs of the suite at
/// the same time empty the tables of one another: a test that writes a row while the
/// other run empties the table reads nothing back, and the failure is reported by the
/// test and not by the run that caused it. The environment gives every run a database of
/// its own.
/// </remarks>
public class TestDatabaseNameTests
{
    [Fact]
    public void The_suite_has_a_database_of_its_own_when_the_environment_names_none()
    {
        Assert.Equal("workflow_manager_infrastructure_test", TestDatabase.DatabaseNameFor(null));
        Assert.Equal("workflow_manager_infrastructure_test", TestDatabase.DatabaseNameFor("   "));
    }

    [Fact]
    public void The_environment_names_the_database_of_the_run()
    {
        var named = Environment.GetEnvironmentVariable("WM_INFRA_TEST_DATABASE");

        Assert.Equal(TestDatabase.DatabaseNameFor(named), TestDatabase.Database);
    }
}
