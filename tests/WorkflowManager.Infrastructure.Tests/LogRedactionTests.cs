using Serilog;
using Serilog.Core;
using Serilog.Events;
using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Tests;

public class LogRedactionTests
{
    /// <summary>
    /// The events the pipeline of the test collected.
    /// </summary>
    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    [Fact]
    public void A_dictionary_that_is_logged_is_masked_in_the_event()
    {
        // The finding of the audit was that the transformation of the platform never sees a
        // dictionary: Serilog builds the value of one on its own. The policy and the
        // enricher of the platform are what mask it.
        var sink = new CollectingSink();

        var logger = PlatformLogger(sink);

        logger.Information(
            "{@Payload}",
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["UserName"] = "fekry",
                ["Password"] = "hunter2",
            });

        var rendered = Assert.Single(sink.Events).Properties["Payload"].ToString();

        Assert.DoesNotContain("hunter2", rendered, StringComparison.Ordinal);
        Assert.Contains(LogRedaction.Masked, rendered, StringComparison.Ordinal);
        Assert.Contains("fekry", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nested_dictionary_is_masked()
    {
        var sink = new CollectingSink();

        var logger = PlatformLogger(sink);

        logger.Information(
            "{@Payload}",
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["User"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["Name"] = "fekry",
                    ["AccessToken"] = "abc.def.ghi",
                },
            });

        var rendered = Assert.Single(sink.Events).Properties["Payload"].ToString();

        Assert.DoesNotContain("abc.def.ghi", rendered, StringComparison.Ordinal);
        Assert.Contains(LogRedaction.Masked, rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void A_record_with_a_sensitive_property_is_masked()
    {
        var sink = new CollectingSink();

        var logger = PlatformLogger(sink);

        logger.Information(
            "{@Payload}",
            new Credentials("fekry", "hunter2"));

        var rendered = Assert.Single(sink.Events).Properties["Payload"].ToString();

        Assert.DoesNotContain("hunter2", rendered, StringComparison.Ordinal);
        Assert.Contains(LogRedaction.Masked, rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sensitive_value_that_is_logged_on_its_own_is_masked()
    {
        var sink = new CollectingSink();

        var logger = PlatformLogger(sink);

        logger.Information("The token of the caller is {AccessToken}.", "abc.def.ghi");

        var rendered = Assert.Single(sink.Events).Properties["AccessToken"].ToString();

        Assert.DoesNotContain("abc.def.ghi", rendered, StringComparison.Ordinal);
        Assert.Contains(LogRedaction.Masked, rendered, StringComparison.Ordinal);
    }

    /// <summary>
    /// The logger of the platform, with the policy and the enricher that mask the values.
    /// </summary>
    private static ILogger PlatformLogger(CollectingSink sink) =>
        new LoggerConfiguration()
            .Destructure.With(new SensitiveDataRedactionPolicy())
            .Enrich.With(new SensitivePropertyEnricher())
            .WriteTo.Sink(sink)
            .CreateLogger();

    private sealed record Credentials(string UserName, string Password);

    [Fact]
    public void A_sensitive_value_is_masked()
    {
        var source = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["UserName"] = "fekry",
            ["Password"] = "hunter2",
            ["AccessToken"] = "abc.def.ghi",
            ["ConnectionString"] = "Host=localhost;Password=x",
        };

        var redacted = (IDictionary<string, object>)LogRedaction.Transform(source);

        Assert.Equal("fekry", redacted["UserName"]);
        Assert.Equal(LogRedaction.Masked, redacted["Password"]);
        Assert.Equal(LogRedaction.Masked, redacted["AccessToken"]);
        Assert.Equal(LogRedaction.Masked, redacted["ConnectionString"]);
    }

    [Fact]
    public void The_names_are_matched_without_regard_to_case()
    {
        var source = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["accesstoken"] = "abc",
            ["SECRET"] = "abc",
        };

        var redacted = (IDictionary<string, object>)LogRedaction.Transform(source);

        Assert.Equal(LogRedaction.Masked, redacted["accesstoken"]);
        Assert.Equal(LogRedaction.Masked, redacted["SECRET"]);
    }

    [Fact]
    public void An_ordinary_value_is_left_alone()
    {
        var source = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["UserName"] = "fekry",
        };

        var redacted = (IDictionary<string, object>)LogRedaction.Transform(source);

        Assert.Equal("fekry", redacted["UserName"]);
    }
}
