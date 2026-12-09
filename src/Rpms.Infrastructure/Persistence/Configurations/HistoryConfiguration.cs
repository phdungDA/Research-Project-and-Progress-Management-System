using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rpms.Domain.History;
using Rpms.Infrastructure.Identity;

namespace Rpms.Infrastructure.Persistence.Configurations;

// SRS 5.2 Workflow_Status_History: polymorphic reference (entity_type + entity_id), so no FK to the entity.

public class WorkflowStatusHistoryConfiguration : IEntityTypeConfiguration<WorkflowStatusHistory>
{
    public void Configure(EntityTypeBuilder<WorkflowStatusHistory> b)
    {
        b.ToTable("Workflow_Status_History");
        b.HasKey(x => x.HistoryId);
        b.Property(x => x.FromStatus).HasMaxLength(30).IsUnicode(false);
        b.Property(x => x.ToStatus).HasMaxLength(30).IsUnicode(false);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ChangedBy);
    }
}
