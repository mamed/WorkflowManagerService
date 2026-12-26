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
    public void The_payloads_that_the_specification_forbids_are_masked()
    {
        // Annex E of the specification of the CMS: the prompts, the bodies, the
        // subjects, the notes, the recipients, the emails, the file names, the text of
        // an OCR, the PINs, the output and the reason of a proposal, and the free-form
        // metadata must not reach the telemetry.
        var source = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["Prompt"] = "the prompt",
            ["Body"] = "the body",
            ["Subject"] = "the subject",
            ["Note"] = "the note",
            ["Recipients"] = "the recipients",
            ["Email"] = "citizen@example.gov",
            ["FileName"] = "the-letter.pdf",
            ["OcrText"] = "the text of the page",
            ["Pin"] = "4711",
            ["Proposal.Output"] = "the answer",
            ["Proposal.Rationale"] = "the reason",
            ["Metadata"] = "anything at all",
        };

        var redacted = (IDictionary<string, object>)LogRedaction.Transform(source);

        foreach (var name in source.Keys)
        {
            Assert.Equal(LogRedaction.Masked, redacted[name]);
        }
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

    [Fact]
    public void A_dictionary_value_in_the_enricher_masks_sensitive_keys()
    {
        var enricher = new SensitivePropertyEnricher();
        var dict = new DictionaryValue(
        [
            new KeyValuePair<ScalarValue, LogEventPropertyValue>(new ScalarValue("UserName"), new ScalarValue("fekry")),
            new KeyValuePair<ScalarValue, LogEventPropertyValue>(new ScalarValue("ApiKey"), new ScalarValue("super-secret")),
        ]);

        var logEvent = new LogEvent(
            DateTimeOffset.UtcNow,
            LogEventLevel.Information,
            exception: null,
            new MessageTemplate([]),
            [new LogEventProperty("Payload", dict)]);

        enricher.Enrich(logEvent, null!);

        var rendered = logEvent.Properties["Payload"].ToString();
        Assert.DoesNotContain("super-secret", rendered, StringComparison.Ordinal);
        Assert.Contains(LogRedaction.Masked, rendered, StringComparison.Ordinal);
        Assert.Contains("fekry", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cyclic_dictionary_does_not_overflow_the_stack()
    {
        var sink = new CollectingSink();
        var logger = PlatformLogger(sink);

        var cyclic = new Dictionary<string, object>(StringComparer.Ordinal);
        cyclic["Self"] = cyclic;
        cyclic["Password"] = "hunter2";

        logger.Information("{@Payload}", cyclic);

        var rendered = Assert.Single(sink.Events).Properties["Payload"].ToString();
        Assert.DoesNotContain("hunter2", rendered, StringComparison.Ordinal);
    }
}
