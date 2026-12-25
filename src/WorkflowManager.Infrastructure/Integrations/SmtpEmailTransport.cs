using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Email;

namespace WorkflowManager.Infrastructure.Integrations;

/// <summary>
/// Carries the mail of the CMS out to the relay over SMTP.
/// </summary>
/// <remarks>
/// The identity of the mail is the key of the write that queued it: it travels in the
/// <c>Message-ID</c> of the mail, so a message that is carried out twice — because the
/// worker that carried it out died before it could write it down — carries the same
/// identity out, and the receiver can tell the two apart.
/// <para>
/// A relay that is down, a connection that breaks and a relay that is busy are failures
/// that another try may fix, and the message waits for its next try. A relay that refuses
/// the address or the mail itself is a failure that no try will fix, and the message is
/// given up on.
/// </para>
/// </remarks>
public sealed class SmtpEmailTransport(SmtpOptions options) : IEmailTransport
{
    public async Task<EmailDeliveryOutcome> SendAsync(
        EmailOutboxMessage message,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        using var mail = new MailMessage(options.From, message.Recipient, message.Subject, message.Body)
        {
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };

        // The identity of the mail is the key of the write, and it is the header the
        // receiver reads to tell two carries of the same mail apart.
        mail.Headers.Add("Message-ID", message.MessageId);

        using var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = options.EnableSsl,
            Timeout = options.TimeoutSeconds * 1000,
            DeliveryMethod = SmtpDeliveryMethod.Network,
        };

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            client.Credentials = new NetworkCredential(options.UserName, options.Password ?? string.Empty);
        }

        try
        {
            await client.SendMailAsync(mail, cancellationToken);
        }
        catch (SmtpException failure)
        {
            return IsPermanent(failure) ? EmailDeliveryOutcome.PermanentFailure(failure.Message)
                : EmailDeliveryOutcome.TransientFailure(failure.Message);
        }
        catch (SocketException failure)
        {
            // The relay is not there, or the connection broke: another try may find it.
            return EmailDeliveryOutcome.TransientFailure(failure.Message);
        }
        catch (TimeoutException failure)
        {
            return EmailDeliveryOutcome.TransientFailure(failure.Message);
        }

        return EmailDeliveryOutcome.Success();
    }

    /// <summary>
    /// Whether the relay refused the mail for good.
    /// </summary>
    /// <remarks>
    /// The relay says what is wrong with the mail itself: the address is not there, the
    /// mail is too big, the sender is refused. The relay that is busy or that has no
    /// service at the moment is another try's business.
    /// </remarks>
    private static bool IsPermanent(SmtpException failure) =>
        failure.StatusCode is SmtpStatusCode.MailboxUnavailable
            or SmtpStatusCode.MailboxNameNotAllowed
            or SmtpStatusCode.ExceededStorageAllocation
            or SmtpStatusCode.InsufficientStorage
            or SmtpStatusCode.ClientNotPermitted
            or SmtpStatusCode.CommandNotImplemented
            or SmtpStatusCode.CommandUnrecognized
            or SmtpStatusCode.SyntaxError;
}
