using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rpms.Domain.Budgets;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Expenses;
using Rpms.Domain.Milestones;
using Rpms.Domain.Projects;
using Rpms.Infrastructure.Identity;

namespace Rpms.Infrastructure.Persistence.Configurations;

// SRS 5.1 #09–#13 and 5.2 Final_Evaluation.

public class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.ToTable("Project", t => t.HasCheckConstraint("CK_Project_Dates", "[start_date] < [end_date]"));
        b.HasKey(x => x.ProjectId);
        b.Property(x => x.ProjectCode).HasMaxLength(20).IsUnicode(false);
        b.Property(x => x.CancelReason).HasMaxLength(1000);
        b.HasIndex(x => x.ProposalId).IsUnique();
        b.HasIndex(x => x.ProjectCode).IsUnique();
        b.HasOne(x => x.Proposal).WithOne().HasForeignKey<Project>(x => x.ProposalId);
        b.HasOne(x => x.Organisation).WithMany().HasForeignKey(x => x.OrgId);
    }
}

public class FinalEvaluationConfiguration : IEntityTypeConfiguration<FinalEvaluation>
{
    public void Configure(EntityTypeBuilder<FinalEvaluation> b)
    {
        b.ToTable("Final_Evaluation", t => t.HasCheckConstraint("CK_Final_Evaluation_Score", "[score] BETWEEN 0 AND 100"));
        b.HasKey(x => x.EvaluationId);
        b.Property(x => x.Score).HasPrecision(5, 2);
        b.HasIndex(x => x.ProjectId).IsUnique();
        b.HasOne(x => x.Project).WithOne().HasForeignKey<FinalEvaluation>(x => x.ProjectId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CommitteeUserId);
    }
}

public class MilestoneConfiguration : IEntityTypeConfiguration<Milestone>
{
    public void Configure(EntityTypeBuilder<Milestone> b)
    {
        b.ToTable("Milestone", t => t.HasCheckConstraint("CK_Milestone_CompletionPct", "[completion_pct] BETWEEN 0 AND 100"));
        b.HasKey(x => x.MilestoneId);
        b.Property(x => x.Code).HasMaxLength(50).IsUnicode(false);
        b.Property(x => x.Title).HasMaxLength(200);
        b.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId);
    }
}

public class DeliverableConfiguration : IEntityTypeConfiguration<Deliverable>
{
    public void Configure(EntityTypeBuilder<Deliverable> b)
    {
        b.ToTable("Deliverable");
        b.HasKey(x => x.DeliverableId);
        b.Property(x => x.Title).HasMaxLength(300);
        b.Property(x => x.BlobName).HasMaxLength(300);
        b.Property(x => x.OriginalFileName).HasMaxLength(260);
        b.Property(x => x.RejectReason).HasMaxLength(1000);
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId);
        b.HasOne(x => x.Milestone).WithMany().HasForeignKey(x => x.MilestoneId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.SubmittedBy);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.VerifiedBy);
    }
}

public class BudgetConfiguration : IEntityTypeConfiguration<Budget>
{
    public void Configure(EntityTypeBuilder<Budget> b)
    {
        b.ToTable("Budget");
        b.HasKey(x => x.BudgetId);
        b.HasIndex(x => new { x.ProjectId, x.Category }).IsUnique();
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId);
    }
}

public class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> b)
    {
        b.ToTable("Expense", t => t.HasCheckConstraint("CK_Expense_Amount", "[amount] > 0"));
        b.HasKey(x => x.ExpenseId);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.InvoiceRef).HasMaxLength(100);
        b.Property(x => x.RejectReason).HasMaxLength(1000);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.BudgetId, x.Status });
        b.HasOne(x => x.Budget).WithMany().HasForeignKey(x => x.BudgetId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedBy);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ApprovedBy);
    }
}
