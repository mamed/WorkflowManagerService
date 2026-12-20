using Xunit.Abstractions;
using Xunit.Sdk;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// Builds the test case of a database test.
/// </summary>
/// <remarks>
/// The case asks whether the server answers when the test runs and not when it is
/// discovered: a discovery that probes the database opens a connection to the live
/// server even when the run filters the database tests out.
/// </remarks>
public sealed class PostgresFactDiscoverer : IXunitTestCaseDiscoverer
{
    private readonly IMessageSink _diagnosticMessageSink;

    public PostgresFactDiscoverer(IMessageSink diagnosticMessageSink)
    {
        _diagnosticMessageSink = diagnosticMessageSink;
    }

    public IEnumerable<IXunitTestCase> Discover(
        ITestFrameworkDiscoveryOptions discoveryOptions,
        ITestMethod testMethod,
        IAttributeInfo factAttribute)
    {
        return new IXunitTestCase[]
        {
            new PostgresTestCase(
                _diagnosticMessageSink,
                TestMethodDisplay.ClassAndMethod,
                TestMethodDisplayOptions.None,
                testMethod,
                null!),
        };
    }
}

/// <summary>
/// A test case of a database test. A server that does not answer turns the test into a
/// skipped one, and the test is not failed.
/// </summary>
public sealed class PostgresTestCase : XunitTestCase
{
#pragma warning disable CS0618 // The base constructor is the one the de-serializer uses.
    public PostgresTestCase()
    {
    }
#pragma warning restore CS0618

    public PostgresTestCase(
        IMessageSink diagnosticMessageSink,
        TestMethodDisplay defaultDisplayName,
        TestMethodDisplayOptions defaultDisplayOptions,
        ITestMethod testMethod,
        object[] testMethodArguments)
        : base(diagnosticMessageSink, defaultDisplayName, defaultDisplayOptions, testMethod, testMethodArguments)
    {
    }

    public override Task<RunSummary> RunAsync(
        IMessageSink diagnosticMessageSink,
        IMessageBus messageBus,
        object[] constructorArguments,
        ExceptionAggregator exceptionAggregator,
        CancellationTokenSource cancellationTokenSource)
    {
        if (!PostgresDatabase.IsReachable())
        {
            SkipReason = "PostgreSQL is not reachable; start it with 'docker compose up -d postgres'.";
        }

        return base.RunAsync(
            diagnosticMessageSink,
            messageBus,
            constructorArguments,
            exceptionAggregator,
            cancellationTokenSource);
    }
}
