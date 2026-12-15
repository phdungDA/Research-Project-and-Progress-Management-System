using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rpms.Domain.Decisions;
using Rpms.Domain.Reviews;
using Rpms.Infrastructure.Identity;

namespace Rpms.Infrastructure.Persistence.Configurations;

// SRS 5.1 #07, #08 and 5.2 Review_Score, COI_Declaration.

public class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> b)
    {
        b.ToTable("Review");
        b.HasKey(x => x.ReviewId);
        b.Property(x => x.TotalScore).HasPrecision(5, 2);
        b.Property(x => x.DeclineNote).HasMaxLength(1000);
        b.HasIndex(x => new { x.ProposalId, x.ReviewerId, x.RoundNo }).IsUnique();
        b.HasIndex(x => new { x.ReviewerId, x.Status });
        b.HasOne(x => x.Proposal).WithMany().HasForeignKey(x => x.ProposalId);
        b.HasOne(x => x.Reviewer).WithMany().HasForeignKey(x => x.ReviewerId);
    }
}

public class ReviewScoreConfiguration : IEntityTypeConfiguration<ReviewScore>
{
    public void Configure(EntityTypeBuilder<ReviewScore> b)
    {
        b.ToTable("Review_Score", t => t.HasCheckConstraint("CK_Review_Score_Score", "[score] >= 0"));
        b.HasKey(x => new { x.ReviewId, x.CriterionId });
        b.Property(x => x.Score).HasPrecision(5, 2);
        b.Property(x => x.Comment).HasMaxLength(2000);
        b.HasOne(x => x.Review).WithMany(x => x.Scores).HasForeignKey(x => x.ReviewId);
        b.HasOne(x => x.Criterion).WithMany().HasForeignKey(x => x.CriterionId);
    }
}

public class CoiDeclarationConfiguration : IEntityTypeConfiguration<CoiDeclaration>
{
    public void Configure(EntityTypeBuilder<CoiDeclaration> b)
    {
        b.ToTable("COI_Declaration");
        b.HasKey(x => x.CoiId);
        b.Property(x => x.Reason).HasMaxLength(1000);
        b.HasIndex(x => new { x.ReviewerId, x.ProposalId }).IsUnique();
        b.HasOne(x => x.Reviewer).WithMany().HasForeignKey(x => x.ReviewerId);
        b.HasOne(x => x.Proposal).WithMany().HasForeignKey(x => x.ProposalId);
    }
}

public class DecisionConfiguration : IEntityTypeConfiguration<Decision>
{
    public void Configure(EntityTypeBuilder<Decision> b)
    {
        // approved_budget and project_start_date are required when the outcome is APPROVED (SRS 5.1 #08).
        b.ToTable("Decision", t => t.HasCheckConstraint(
            "CK_Decision_Approved",
            "[outcome] <> 'APPROVED' OR ([approved_budget] IS NOT NULL AND [project_start_date] IS NOT NULL)"));
        b.HasKey(x => x.DecisionId);
        b.HasIndex(x => new { x.ProposalId, x.RoundNo }).IsUnique();
        b.HasOne(x => x.Proposal).WithMany().HasForeignKey(x => x.ProposalId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CommitteeUserId);
    }
}
