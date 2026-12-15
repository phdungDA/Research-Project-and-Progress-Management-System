using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rpms.Domain.Proposals;

namespace Rpms.Infrastructure.Persistence.Configurations;

// SRS 5.1 #02 and 5.2 Proposal_Member, Proposal_Keyword, Proposal_Milestone, Proposal_Budget_Item.
// Lengths follow proposal_metadata.xsd (title 300, codes 50, keywords 50, milestone titles 200).

public class ProposalConfiguration : IEntityTypeConfiguration<Proposal>
{
    public void Configure(EntityTypeBuilder<Proposal> b)
    {
        b.ToTable("Proposal", t => t.HasCheckConstraint("CK_Proposal_Duration", "[duration_months] BETWEEN 3 AND 60"));
        b.HasKey(x => x.ProposalId);
        b.Property(x => x.Title).HasMaxLength(300);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne(x => x.Call).WithMany().HasForeignKey(x => x.CallId);
        b.HasOne(x => x.Organisation).WithMany().HasForeignKey(x => x.OrgId);
        b.HasIndex(x => x.Status);
    }
}

public class ProposalMemberConfiguration : IEntityTypeConfiguration<ProposalMember>
{
    public void Configure(EntityTypeBuilder<ProposalMember> b)
    {
        b.ToTable("Proposal_Member");
        b.HasKey(x => new { x.ProposalId, x.ResearcherId });
        // BR-02: at most one PI per proposal, enforced by SQL Server.
        b.HasIndex(x => x.ProposalId).IsUnique().HasFilter("[is_pi] = 1").HasDatabaseName("UX_Proposal_Member_SinglePi");
        b.HasOne(x => x.Proposal).WithMany(x => x.Members).HasForeignKey(x => x.ProposalId);
        b.HasOne(x => x.Researcher).WithMany().HasForeignKey(x => x.ResearcherId);
    }
}

public class ProposalKeywordConfiguration : IEntityTypeConfiguration<ProposalKeyword>
{
    public void Configure(EntityTypeBuilder<ProposalKeyword> b)
    {
        b.ToTable("Proposal_Keyword");
        b.HasKey(x => new { x.ProposalId, x.Keyword });
        b.Property(x => x.Keyword).HasMaxLength(50);
        b.HasOne(x => x.Proposal).WithMany(x => x.Keywords).HasForeignKey(x => x.ProposalId);
    }
}

public class ProposalMilestoneConfiguration : IEntityTypeConfiguration<ProposalMilestone>
{
    public void Configure(EntityTypeBuilder<ProposalMilestone> b)
    {
        b.ToTable("Proposal_Milestone", t => t.HasCheckConstraint("CK_Proposal_Milestone_TargetMonth", "[target_month] BETWEEN 1 AND 60"));
        b.HasKey(x => new { x.ProposalId, x.Code });
        b.Property(x => x.Code).HasMaxLength(50).IsUnicode(false);
        b.Property(x => x.Title).HasMaxLength(200);
        b.HasOne(x => x.Proposal).WithMany(x => x.Milestones).HasForeignKey(x => x.ProposalId);
    }
}

public class ProposalBudgetItemConfiguration : IEntityTypeConfiguration<ProposalBudgetItem>
{
    public void Configure(EntityTypeBuilder<ProposalBudgetItem> b)
    {
        b.ToTable("Proposal_Budget_Item", t => t.HasCheckConstraint("CK_Proposal_Budget_Item_Amount", "[amount] > 0"));
        b.HasKey(x => new { x.ProposalId, x.Category });
        b.HasOne(x => x.Proposal).WithMany(x => x.BudgetItems).HasForeignKey(x => x.ProposalId);
    }
}
