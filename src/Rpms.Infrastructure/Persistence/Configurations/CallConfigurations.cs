using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rpms.Domain.Calls;
using Rpms.Infrastructure.Identity;

namespace Rpms.Infrastructure.Persistence.Configurations;

// SRS 5.1 #01, #06 and 5.2 Call_Committee.

public class CallConfiguration : IEntityTypeConfiguration<Call>
{
    public void Configure(EntityTypeBuilder<Call> b)
    {
        b.ToTable("Call", t =>
        {
            t.HasCheckConstraint("CK_Call_Dates", "[open_date] < [close_date]");
            t.HasCheckConstraint("CK_Call_MaxBudget", "[max_budget] > 0");
        });
        b.HasKey(x => x.CallId);
        b.Property(x => x.Code).HasMaxLength(50).IsUnicode(false);
        b.Property(x => x.Title).HasMaxLength(300);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public class CriterionConfiguration : IEntityTypeConfiguration<Criterion>
{
    public void Configure(EntityTypeBuilder<Criterion> b)
    {
        b.ToTable("Criterion");
        b.HasKey(x => x.CriterionId);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.WeightPercent).HasPrecision(5, 2);
        b.Property(x => x.MaxScore).HasPrecision(5, 2);
        b.HasOne(x => x.Call).WithMany(x => x.Criteria).HasForeignKey(x => x.CallId);
    }
}

public class CallCommitteeConfiguration : IEntityTypeConfiguration<CallCommittee>
{
    public void Configure(EntityTypeBuilder<CallCommittee> b)
    {
        b.ToTable("Call_Committee");
        b.HasKey(x => new { x.CallId, x.UserId });
        b.HasOne(x => x.Call).WithMany(x => x.Committee).HasForeignKey(x => x.CallId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
    }
}
