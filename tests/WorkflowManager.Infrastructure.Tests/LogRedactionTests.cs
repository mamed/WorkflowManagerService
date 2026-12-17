using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Tests;

public class LogRedactionTests
{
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
