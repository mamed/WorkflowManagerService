namespace WorkflowManager.Infrastructure.Integrations;

/// <summary>
/// The relay the platform carries the mail of the CMS out to.
/// </summary>
/// <remarks>
/// The relay is named by the deployment, and a deployment without a relay has no
/// transport at all: the outbox then holds its messages instead of marking them as
/// carried out and losing them. The sender of the mail is named here as well, because
/// the relay refuses a mail that has no sender.
/// </remarks>
public sealed class SmtpOptions
{
    /// <summary>The address of the relay.</summary>
    public string Host { get; set; } = "localhost";

    /// <summary>The port of the relay.</summary>
    public int Port { get; set; } = 25;

    /// <summary>Whether the relay wants TLS.</summary>
    public bool EnableSsl { get; set; }

    /// <summary>The address the mails are sent from.</summary>
    public string From { get; set; } = "noreply@localhost";

    /// <summary>The name the relay knows the platform by, when it wants one.</summary>
    public string? UserName { get; set; }

    /// <summary>The secret of the name, when the relay wants one.</summary>
    public string? Password { get; set; }

    /// <summary>How long the platform waits for the relay, in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 30;
}
