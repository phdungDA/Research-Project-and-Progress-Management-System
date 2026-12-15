using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Rpms.Application.Common;
using Rpms.Contracts.Projects;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Projects;

namespace Rpms.Application.Projects;

// ACTIVE → EVALUATED → CLOSED and ACTIVE → CANCELLED (SRS 2.2).
public sealed partial class ProjectService
{
    public async Task<FinalEvaluationResponse> EvaluateAsync(
        int projectId, FinalEvaluationRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var project = await LockAndLoadAsync(projectId, ct);

        // BR-05: on the committee of the call and not a member of the project.
        if (!await access.IsProjectCommitteeAsync(projectId, ct) || await access.IsProjectMemberAsync(projectId, ct))
        {
            throw new ForbiddenException(
                $"Only a committee member of the call who is not in project {projectId} can evaluate it.",
                ErrorCodes.CommitteeUnauthorized);
        }

        EnsureStatus(project, ProjectStatus.Active, "evaluated");
        await EnsureReadyForEvaluationAsync(projectId, ct);

        var evaluation = new FinalEvaluation
        {
            ProjectId = projectId,
            CommitteeUserId = user.UserId,
            Score = request.Score!.Value,
            Grade = FinalGrading.Of(request.Score.Value),
            Comments = string.IsNullOrWhiteSpace(request.Comments) ? null : request.Comments.Trim(),
            EvaluatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.FinalEvaluations.Add(evaluation);
        Move(project, ProjectStatus.Evaluated);
        await CommitAsync(transaction, ct);

        return (await EvaluationAsync(projectId, ct))!;
    }

    public async Task<ProjectDetailResponse> CloseAsync(int projectId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var project = await LockAndLoadAsync(projectId, ct);
        EnsureStatus(project, ProjectStatus.Evaluated, "closed");

        Move(project, ProjectStatus.Closed);
        await CommitAsync(transaction, ct);

        return await GetAsync(projectId, ct);
    }

    public async Task<ProjectDetailResponse> CancelAsync(
        int projectId, CancelProjectRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var project = await LockAndLoadAsync(projectId, ct);
        EnsureStatus(project, ProjectStatus.Active, "cancelled");

        var reason = request.Reason.Trim();
        project.CancelReason = reason;
        Move(project, ProjectStatus.Cancelled, reason);
        await RejectPendingExpensesAsync(projectId, reason, ct);
        await CommitAsync(transaction, ct);

        return await GetAsync(projectId, ct);
    }

    /// <summary>
    /// SRS 2.2: every PENDING_PI / PENDING_RO expense of a cancelled project becomes REJECTED in the same transaction.
    /// PLAN.md gives this to module C; replace it with C's RejectPendingExpenses once the Expenses module exists.
    /// </summary>
    private async Task RejectPendingExpensesAsync(int projectId, string reason, CancellationToken ct)
    {
        var pending = await db.Expenses
            .Where(e => e.Budget!.ProjectId == projectId
                        && (e.Status == ExpenseStatus.PendingPi || e.Status == ExpenseStatus.PendingRo))
            .ToListAsync(ct);
        foreach (var expense in pending)
        {
            history.Record<ExpenseStatus>(
                WorkflowEntityType.Expense, expense.ExpenseId, expense.Status, ExpenseStatus.Rejected, reason);
            expense.Status = ExpenseStatus.Rejected;
            expense.RejectReason = reason;
        }
    }

    /// <summary>
    /// BR-09: every milestone COMPLETED, every required deliverable VERIFIED and no expense still
    /// PENDING_PI / PENDING_RO (the PI and the RO settle them before the evaluation).
    /// </summary>
    private async Task EnsureReadyForEvaluationAsync(int projectId, CancellationToken ct)
    {
        var milestones = await db.Milestones
            .CountAsync(m => m.ProjectId == projectId && m.Status != MilestoneStatus.Completed, ct);
        var deliverables = await db.Deliverables.CountAsync(
            d => d.ProjectId == projectId && d.IsRequired && d.Status != DeliverableStatus.Verified, ct);
        var pendingExpenses = await db.Expenses.CountAsync(
            e => e.Budget!.ProjectId == projectId
                 && (e.Status == ExpenseStatus.PendingPi || e.Status == ExpenseStatus.PendingRo), ct);
        if (milestones > 0 || deliverables > 0 || pendingExpenses > 0)
        {
            throw new BusinessRuleException(ErrorCodes.ProjectNotReady,
                $"Project {projectId} still has {milestones} milestones not completed, {deliverables} required deliverables not verified and {pendingExpenses} expenses pending approval.");
        }
    }

    /// <summary>
    /// Takes a write lock on the project row (the update changes nothing) until the transaction ends, so an
    /// evaluation, a close and a cancellation of one project run one after another.
    /// </summary>
    private async Task<Project> LockAndLoadAsync(int projectId, CancellationToken ct)
    {
        await db.Projects.Where(p => p.ProjectId == projectId)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, p => p.Status), ct);
        return await db.Projects.SingleOrDefaultAsync(p => p.ProjectId == projectId, ct)
            ?? throw new NotFoundException("Project", projectId);
    }

    private static void EnsureStatus(Project project, ProjectStatus required, string action)
    {
        if (project.Status != required)
        {
            throw new StateTransitionException(
                $"Project {project.ProjectId} is {EnumText.ToApi(project.Status)}; only a {EnumText.ToApi(required)} project can be {action}.");
        }
    }

    private void Move(Project project, ProjectStatus to, string? note = null)
    {
        history.Record<ProjectStatus>(WorkflowEntityType.Project, project.ProjectId, project.Status, to, note);
        project.Status = to;
    }

    private async Task CommitAsync(IDbContextTransaction transaction, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<FinalEvaluationResponse?> EvaluationAsync(int projectId, CancellationToken ct)
    {
        var e = await db.FinalEvaluations.AsNoTracking().SingleOrDefaultAsync(x => x.ProjectId == projectId, ct);
        if (e is null)
        {
            return null;
        }

        var name = await db.Researchers.Where(r => r.UserId == e.CommitteeUserId)
            .Select(r => r.FullName).SingleOrDefaultAsync(ct);
        return new FinalEvaluationResponse(
            e.EvaluationId, e.ProjectId, e.Score, EnumText.ToApi(e.Grade), e.Comments, e.CommitteeUserId, name,
            e.EvaluatedAt);
    }
}
