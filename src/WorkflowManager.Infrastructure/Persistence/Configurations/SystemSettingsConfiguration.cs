using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

public sealed class SystemSettingsEntityConfiguration : IEntityTypeConfiguration<SystemSettingsEntity>
{
    public void Configure(EntityTypeBuilder<SystemSettingsEntity> builder)
    {
        // The name of the table is written down once: the configuration of the table is
        // the one place that names it, and the store that writes the row reads the name
        // from the model of this configuration.
        builder.ToTable(WorkflowManagerTables.SystemSettings);

        // The settings belong to a tenant, and a tenant has one row of them: the
        // retention of the audit of one tenant is not the retention of the audit of
        // another one.
        builder.HasKey(settings => settings.TenantId);
        builder.Property(settings => settings.TenantId).HasMaxLength(128).IsRequired();
        builder.Property(settings => settings.DefaultTimeZone).HasMaxLength(64).IsRequired();
        builder.Property(settings => settings.UpdatedBy).HasMaxLength(128);

        // The version of the record: it starts at one, and it is the token a caller
        // sends back in If-Match.
        builder.Property(settings => settings.Version).HasDefaultValue(1);
    }
}
