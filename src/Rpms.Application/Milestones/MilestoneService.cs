using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Contracts.Common;
using Rpms.Contracts.Milestones;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Milestones;

namespace Rpms.Application.Milestones;

/// <summary>
/// Milestones of a project (SRS 2.2, 6.2 BR-04 (4), BR-10 (3)(4)). A milestone is not one of the entities that
/// write Workflow_Status_History (SRS 2.1).
/// </summary>
public sealed class MilestoneService(
    IRpmsDbContext db,
    ICurrentUser user,
    IRecordAccessService access,
    TimeProvider clock) : IMilestoneService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public async Task<PagedResult<MilestoneResponse>> ListAsync(int projectId, MilestoneListQuery query, CancellationToken ct)
    {
        await db.EnsureCanViewProjectAsync(access, user, projectId, ct);
        var milestones = db.Milestones.AsNoTracking().Where(m => m.ProjectId == projectId);

        if (EnumText.TryParse<MilestoneStatus>(query.Status, out var status))
        {
            milestones = milestones.Where(m => m.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            milestones = milestones.Where(m => m.Code.Contains(term) || m.Title.Contains(term));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("code", false) => milestones.OrderBy(m => m.Code),
            ("code", true) => milestones.OrderByDescending(m => m.Code),
            ("title", false) => milestones.OrderBy(m => m.Title).ThenBy(m => m.MilestoneId),
            ("title", true) => milestones.OrderByDescending(m => m.Title).ThenBy(m => m.MilestoneId),
            ("completionpct", false) => milestones.OrderBy(m => m.CompletionPct).ThenBy(m => m.MilestoneId),
            ("completionpct", true) => milestones.OrderByDescending(m => m.CompletionPct).ThenBy(m => m.MilestoneId),
            ("status", false) => milestones.OrderBy(m => m.Status).ThenBy(m => m.MilestoneId),
            ("status", true) => milestones.OrderByDescending(m => m.Status).ThenBy(m => m.MilestoneId),
            (_, true) => milestones.OrderByDescending(m => m.DueDate).ThenBy(m => m.MilestoneId),
            _ => milestones.OrderBy(m => m.DueDate).ThenBy(m => m.MilestoneId),
        };

        var page = await ordered.ToPagedResultAsync(query, ct);
        var today = Today();
        return PagedResult<MilestoneResponse>.Create(
            page.Items.Select(m => ToResponse(m, today)).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<MilestoneResponse> CreateAsync(int projectId, MilestoneRequest request, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct))
        {
            throw new NotFoundException("Project", projectId);
        }

        await access.EnsureProjectPiAsync(projectId, ct);
        await db.EnsureProjectActiveAsync(projectId, ct);
        await EnsureWithinProjectAsync(projectId, request.DueDate, ct);
        await EnsureCodeFreeAsync(projectId, request.Code, null, ct);

        var milestone = new Milestone
        {
            ProjectId = projectId,
            Code = request.Code,
            Title = request.Title.Trim(),
            DueDate = request.DueDate,
            Status = MilestoneStatus.Planned,
        };
        db.Milestones.Add(milestone);
        await SaveAsync(ct);
        return ToResponse(milestone, Today());
    }

    public async Task<MilestoneResponse> UpdateAsync(int milestoneId, MilestoneRequest request, CancellationToken ct)
    {
        var milestone = await LoadAsync(milestoneId, ct);
        await access.EnsureProjectPiAsync(milestone.ProjectId, ct);
        await db.EnsureProjectActiveAsync(milestone.ProjectId, ct);
        if (milestone.Status == MilestoneStatus.Completed && request.DueDate != milestone.DueDate)
        {
            throw new StateTransitionException($"Milestone {milestoneId} is COMPLETED; its due date cannot change.");
        }

        await EnsureWithinProjectAsync(milestone.ProjectId, request.DueDate, ct);
        await EnsureCodeFreeAsync(milestone.ProjectId, request.Code, milestoneId, ct);

        milestone.Code = request.Code;
        milestone.Title = request.Title.Trim();
        milestone.DueDate = request.DueDate;
        await SaveAsync(ct);
        return ToResponse(milestone, Today());
    }

    public async Task DeleteAsync(int milestoneId, CancellationToken ct)
    {
        var milestone = await LoadAsync(milestoneId, ct);
        await access.EnsureProjectPiAsync(milestone.ProjectId, ct);
        await db.EnsureProjectActiveAsync(milestone.ProjectId, ct);
        if (milestone.Status == MilestoneStatus.Completed)
        {
            throw new StateTransitionException($"Milestone {milestoneId} is COMPLETED and cannot be deleted.");
        }

        if (await db.Deliverables.AnyAsync(d => d.MilestoneId == milestoneId, ct))
        {
            throw new StateTransitionException($"Milestone {milestoneId} has deliverables and cannot be deleted.");
        }

        db.Milestones.Remove(milestone);
        await SaveAsync(ct);
    }

    public async Task<MilestoneResponse> UpdateProgressAsync(
        int milestoneId, MilestoneProgressRequest request, CancellationToken ct)
    {
        var milestone = await LoadAsync(milestoneId, ct);
        await access.EnsureProjectMemberAsync(milestone.ProjectId, ct);
        await db.EnsureProjectActiveAsync(milestone.ProjectId, ct);

        var percent = request.CompletionPct!.Value;
        if (milestone.Status == MilestoneStatus.Completed)
        {
            if (percent < 100)
            {
                throw new StateTransitionException($"Milestone {milestoneId} is COMPLETED; its percentage cannot drop.");
            }

            return ToResponse(milestone, Today()); // already 100%: keep the first completion time
        }

        milestone.CompletionPct = percent;
        if (percent == 100)
        {
            milestone.Status = MilestoneStatus.Completed;
            milestone.CompletedAt = clock.GetUtcNow().UtcDateTime;
        }
        else if (percent > 0)
        {
            // SRS 2.2 has no way back to PLANNED, so a started milestone set to 0% stays IN_PROGRESS.
            milestone.Status = MilestoneStatus.InProgress;
        }

        await SaveAsync(ct);
        return ToResponse(milestone, Today());
    }

    private async Task<Milestone> LoadAsync(int milestoneId, CancellationToken ct) =>
        await db.Milestones.SingleOrDefaultAsync(m => m.MilestoneId == milestoneId, ct)
        ?? throw new NotFoundException("Milestone", milestoneId);

    /// <summary>BR-04 (4): the due date lies within [start_date, end_date] of the project.</summary>
    private async Task EnsureWithinProjectAsync(int projectId, DateOnly dueDate, CancellationToken ct)
    {
        var dates = await db.Projects.Where(p => p.ProjectId == projectId)
            .Select(p => new { p.StartDate, p.EndDate })
            .SingleAsync(ct);
        if (dueDate < dates.StartDate || dueDate > dates.EndDate)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidDateRange,
                $"The due date must be between {dates.StartDate:yyyy-MM-dd} and {dates.EndDate:yyyy-MM-dd}.");
        }
    }

    private async Task EnsureCodeFreeAsync(int projectId, string code, int? ownId, CancellationToken ct)
    {
        if (await db.Milestones.AnyAsync(m => m.ProjectId == projectId && m.Code == code && m.MilestoneId != ownId, ct))
        {
            throw new ValidationException(
                [new ValidationFailure(nameof(MilestoneRequest.Code), $"The project already has a milestone {code}.")]);
        }
    }

    /// <summary>A write at the same moment (same code, or a deliverable added to a deleted milestone) → 409.</summary>
    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new StateTransitionException(
                "The milestone was changed by someone else. Reload it and try again.", ErrorCodes.ConcurrencyConflict);
        }
    }

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(VietnamOffset).DateTime);

    private static MilestoneResponse ToResponse(Milestone m, DateOnly today) => new(
        m.MilestoneId, m.ProjectId, m.Code, m.Title, m.DueDate, m.CompletionPct, EnumText.ToApi(m.Status), m.CompletedAt,
        m.Status != MilestoneStatus.Completed && m.DueDate < today);
}
