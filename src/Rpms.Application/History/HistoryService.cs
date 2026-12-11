using Microsoft.EntityFrameworkCore;
using Rpms.Application.Calls;
using Rpms.Application.Common;
using Rpms.Application.Projects;
using Rpms.Application.Proposals;
using Rpms.Application.Reviews;
using Rpms.Contracts.Common;
using Rpms.Contracts.History;
using Rpms.Domain.Enums;

namespace Rpms.Application.History;

public interface IHistoryService
{
    Task<PagedResult<HistoryEntryResponse>> ListAsync(HistoryQuery query, CancellationToken ct);
}

/// <summary>
/// Reads Workflow_Status_History (SRS 7.2). Access follows the source record: the record is read through its own
/// module first, so a missing record is 404 and a record outside the caller's scope is 403, by the same rules.
/// </summary>
public sealed class HistoryService(
    IRpmsDbContext db,
    IUserDirectory userDirectory,
    ICallService calls,
    IProposalService proposals,
    IReviewService reviews,
    IProjectService projects) : IHistoryService
{
    public async Task<PagedResult<HistoryEntryResponse>> ListAsync(HistoryQuery query, CancellationToken ct)
    {
        // The validator has already required both values.
        EnumText.TryParse<WorkflowEntityType>(query.EntityType, out var type);
        var entityId = query.EntityId!.Value;
        var showActor = await EnsureReadableAsync(type, entityId, ct);

        var rows = db.WorkflowStatusHistory.AsNoTracking()
            .Where(h => h.EntityType == type && h.EntityId == entityId);
        var ordered = query.Descending
            ? rows.OrderByDescending(h => h.ChangedAt).ThenByDescending(h => h.HistoryId)
            : rows.OrderBy(h => h.ChangedAt).ThenBy(h => h.HistoryId);

        var page = await ordered
            .Select(h => new
            {
                h.HistoryId,
                h.FromStatus,
                h.ToStatus,
                h.ChangedBy,
                FullName = db.Researchers.Where(r => r.UserId == h.ChangedBy).Select(r => r.FullName).FirstOrDefault(),
                h.ChangedAt,
                h.Note,
            })
            .ToPagedResultAsync(query, ct);

        // Accounts without a researcher profile (often RO or Admin) are shown by their sign-in email.
        var unnamed = page.Items.Where(x => showActor && x.FullName is null).Select(x => x.ChangedBy).Distinct().ToList();
        var emails = unnamed.Count == 0
            ? (IReadOnlyDictionary<int, string>)new Dictionary<int, string>()
            : await userDirectory.GetEmailsAsync(unnamed, ct);

        return new PagedResult<HistoryEntryResponse>(
            page.Items.Select(x => new HistoryEntryResponse(
                x.HistoryId,
                x.FromStatus,
                x.ToStatus,
                showActor ? x.ChangedBy : null,
                showActor ? x.FullName ?? emails.GetValueOrDefault(x.ChangedBy) : null,
                DateTime.SpecifyKind(x.ChangedAt, DateTimeKind.Utc),
                x.Note)).ToList(),
            page.Page, page.PageSize, page.TotalCount, page.TotalPages);
    }

    /// <summary>Throws 404 or 403 like the source record; returns whether the caller may see who made each change.</summary>
    private async Task<bool> EnsureReadableAsync(WorkflowEntityType type, int id, CancellationToken ct)
    {
        switch (type)
        {
            case WorkflowEntityType.Call:
                await calls.GetAsync(id, ct);
                return true;
            case WorkflowEntityType.Proposal:
                await proposals.GetAsync(id, ct);
                return true;
            case WorkflowEntityType.Review:
                // A caller who gets the review without the reviewer's name must not get it from the history either.
                return (await reviews.GetAsync(id, ct)).Review.ReviewerName is not null;
            case WorkflowEntityType.Project:
                await projects.GetAsync(id, ct);
                return true;
            case WorkflowEntityType.Deliverable:
                // Deliverables and expenses are readable by whoever may read their project (SRS 4.4).
                await projects.GetAsync(
                    await db.Deliverables.Where(d => d.DeliverableId == id).Select(d => (int?)d.ProjectId)
                        .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Deliverable", id), ct);
                return true;
            case WorkflowEntityType.Expense:
                await projects.GetAsync(
                    await db.Expenses.Where(e => e.ExpenseId == id).Select(e => (int?)e.Budget!.ProjectId)
                        .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Expense", id), ct);
                return true;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }
}
