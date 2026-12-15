using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Rpms.Domain.Budgets;
using Rpms.Domain.Calls;
using Rpms.Domain.Decisions;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Expenses;
using Rpms.Domain.History;
using Rpms.Domain.Milestones;
using Rpms.Domain.Organisations;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;
using Rpms.Domain.Researchers;
using Rpms.Domain.Reviews;

namespace Rpms.Application.Common;

/// <summary>
/// Data access used by Application services (implemented by RpmsDbContext in Infrastructure).
/// Services use these sets directly; no repository wrappers (AGENTS.md section 2).
/// </summary>
public interface IRpmsDbContext
{
    DbSet<Organisation> Organisations { get; }
    DbSet<Researcher> Researchers { get; }
    DbSet<Reviewer> Reviewers { get; }
    DbSet<Call> Calls { get; }
    DbSet<Criterion> Criteria { get; }
    DbSet<CallCommittee> CallCommittees { get; }
    DbSet<Proposal> Proposals { get; }
    DbSet<ProposalMember> ProposalMembers { get; }
    DbSet<ProposalKeyword> ProposalKeywords { get; }
    DbSet<ProposalMilestone> ProposalMilestones { get; }
    DbSet<ProposalBudgetItem> ProposalBudgetItems { get; }
    DbSet<Review> Reviews { get; }
    DbSet<ReviewScore> ReviewScores { get; }
    DbSet<CoiDeclaration> CoiDeclarations { get; }
    DbSet<Decision> Decisions { get; }
    DbSet<Project> Projects { get; }
    DbSet<FinalEvaluation> FinalEvaluations { get; }
    DbSet<Milestone> Milestones { get; }
    DbSet<Deliverable> Deliverables { get; }
    DbSet<Budget> Budgets { get; }
    DbSet<Expense> Expenses { get; }
    DbSet<WorkflowStatusHistory> WorkflowStatusHistory { get; }

    /// <summary>Needed for explicit transactions (BeginTransactionAsync), for example when a new entity's id must be recorded in the history.</summary>
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
