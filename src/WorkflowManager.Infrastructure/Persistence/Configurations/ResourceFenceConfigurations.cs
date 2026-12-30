using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The monotonic fence of a resource.
/// </summary>
/// <remarks>
/// The resource is the key of the table: one fence per resource, and the fence is the
/// token a lease holder writes under. The fence only grows, so the column is a counter
/// that a lease acquisition takes the next value of.
/// </remarks>
public sealed class ResourceFenceEntityConfiguration
    : IEntityTypeConfiguration<ResourceFenceEntity>
{
    public void Configure(EntityTypeBuilder<ResourceFenceEntity> builder)
    {
        builder.ToTable("resource_fences");

        builder.HasKey(fence => fence.ResourceId);

        // The resource is named by the caller: it is the id of the export job, the id of
        // the dispatch, or any other resource a lease is taken on. It is unbounded text.
        builder.Property(fence => fence.ResourceId).HasColumnType("text");

        builder.Property(fence => fence.Fence).IsRequired();
    }
}
