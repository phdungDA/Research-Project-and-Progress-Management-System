using Microsoft.EntityFrameworkCore;
using Rpms.Domain;
using Rpms.Domain.Budgets;
using Rpms.Domain.Decisions;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;
using Rpms.Domain.Milestones;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Reviews;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Milestones;

/// <summary>A project with its team, for the tests of the project execution modules (milestones, budgets).</summary>
public sealed class ProjectWorld(RpmsApiFactory factory)
{
    public static readonly DateOnly StartDate = new(2025, 1, 1);
    public static readonly DateOnly EndDate = new(2099, 12, 31);
    public const decimal ApprovedBudget = 100_000_000m;

    public ModuleBWorld World { get; } = new(factory);

    public sealed record Setup(
        Account Pi, Account Member, Account Committee, int CallId, int ProjectId, int PersonnelId, int EquipmentId);

    /// <summary>
    /// A project with a PI and a Researcher as members and two budget lines: PERSONNEL 60,000,000 and
    /// EQUIPMENT 30,000,000 of an approved budget of 100,000,000.
    /// </summary>
    public async Task<Setup> ProjectAsync(ProjectStatus status = ProjectStatus.Active)
    {
        var faculty = await World.UnitAsync();
        var pi = await World.AccountAsync(Roles.PrincipalInvestigator, faculty);
        var member = await World.AccountAsync(Roles.Researcher, faculty);
        var committee = await World.AccountAsync(Roles.Committee, faculty);
        var (callId, _) = await World.CallAsync(committee.UserId);
        var proposalId = await World.ProposalAsync(callId, faculty, pi.ResearcherId, ProposalStatus.Approved);

        var (projectId, personnelId, equipmentId) = await World.DbAsync(async db =>
        {
            db.ProposalMembers.Add(new ProposalMember { ProposalId = proposalId, ResearcherId = member.ResearcherId });
            db.Decisions.Add(new Decision
            {
                ProposalId = proposalId, RoundNo = 1, CommitteeUserId = committee.UserId, Outcome = DecisionOutcome.Approved,
                ApprovedBudget = ApprovedBudget, ProjectStartDate = StartDate, DecidedAt = DateTime.UtcNow,
            });
            var project = new Project
            {
                ProposalId = proposalId, OrgId = faculty, ProjectCode = $"T-{Guid.NewGuid():N}"[..20],
                StartDate = StartDate, EndDate = EndDate, Status = status,
            };
            db.Projects.Add(project);
            await db.SaveChangesAsync();

            var personnel = new Budget { ProjectId = project.ProjectId, Category = BudgetCategory.Personnel, PlannedAmount = 60_000_000m };
            var equipment = new Budget { ProjectId = project.ProjectId, Category = BudgetCategory.Equipment, PlannedAmount = 30_000_000m };
            db.Budgets.AddRange(personnel, equipment);
            await db.SaveChangesAsync();
            return (project.ProjectId, personnel.BudgetId, equipment.BudgetId);
        });

        return new Setup(pi, member, committee, callId, projectId, personnelId, equipmentId);
    }

    public Task<int> MilestoneAsync(
        int projectId, string code, int completionPct = 0, DateOnly? dueDate = null) => World.DbAsync(async db =>
    {
        var milestone = new Milestone
        {
            ProjectId = projectId, Code = code, Title = $"Milestone {code}", DueDate = dueDate ?? new DateOnly(2098, 6, 30),
            CompletionPct = completionPct,
            Status = completionPct switch
            {
                100 => MilestoneStatus.Completed,
                0 => MilestoneStatus.Planned,
                _ => MilestoneStatus.InProgress,
            },
            CompletedAt = completionPct == 100 ? DateTime.UtcNow : null,
        };
        db.Milestones.Add(milestone);
        await db.SaveChangesAsync();
        return milestone.MilestoneId;
    });

    public Task<Milestone?> FindMilestoneAsync(int milestoneId) =>
        World.DbAsync(db => db.Milestones.AsNoTracking().SingleOrDefaultAsync(m => m.MilestoneId == milestoneId));

    public Task<int> ExpenseAsync(int budgetId, int createdBy, decimal amount, ExpenseStatus status) =>
        World.DbAsync(db =>
        {
            db.Expenses.Add(new Expense
            {
                BudgetId = budgetId, Description = "Test expense", Amount = amount, Status = status,
                ExpenseDate = StartDate, CreatedBy = createdBy,
            });
            return db.SaveChangesAsync();
        });
}
