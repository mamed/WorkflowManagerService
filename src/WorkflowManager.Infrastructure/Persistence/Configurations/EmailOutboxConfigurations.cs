using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The outbox of the mail of the Correspondence Management System.
/// </summary>
/// <remarks>
/// The table is one of the tables of the CMS, and the names of the tables of the CMS are
/// written down in the CMS itself: the platform stores them and serves them, and a name
/// of the platform is never taken by a table of the CMS — the outbox of the platform is
/// <c>outbox_messages</c>, and the outbox of the CMS is <c>email_outbox</c>.
/// </remarks>
public sealed class EmailOutboxEntityConfiguration
    : IEntityTypeConfiguration<EmailOutboxEntity>
{
    public void Configure(EntityTypeBuilder<EmailOutboxEntity> builder)
    {
        builder.ToTable("email_outbox");

        // The identity of a message is scoped by the tenant, like every other identity
        // of the platform: two tenants may hold a message of the same identifier.
        builder.HasKey(message => new { message.Id, message.TenantId });

        builder.Property(message => message.TenantId).HasMaxLength(128);
        builder.Property(message => message.Recipient).HasMaxLength(320);
        builder.Property(message => message.Subject).HasMaxLength(512);
        builder.Property(message => message.Status).HasMaxLength(32);
        builder.Property(message => message.IdempotencyKey).HasMaxLength(256);
        builder.Property(message => message.LastError).HasMaxLength(2048);

        // The key of the write is the identity of the mail: a message that is written
        // twice under the same key is one message, and the relay that carries it out
        // twice carries the same Message-ID out.
        builder.HasIndex(message => new { message.TenantId, message.IdempotencyKey }).IsUnique();

        // The round of the outbox looks for the messages that may be carried out: they
        // wait, they failed and their next try is due, or they are being carried out and
        // their lease is over.
        builder.HasIndex(message => new { message.Status, message.NextAttemptAtUtc });

        // The item the mail is about is looked up by the item, and the message of an item
        // is read from the item.
        builder.HasIndex(message => new { message.TenantId, message.CorrespondenceId });
    }
}
