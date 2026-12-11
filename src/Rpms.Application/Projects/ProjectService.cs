using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Contracts.Common;
using Rpms.Contracts.Projects;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Projects;

namespace Rpms.Application.Projects;

public sealed partial class ProjectService(
    IRpmsDbContext db,
    ICurrentUser user,
    IRecordAccessService access,
    IStatusHistoryService history,
    TimeProvider clock) : IProjectService
{
    public async Task<PagedResult<ProjectSummaryResponse>> ListAsync(ProjectListQuery query, CancellationToken ct)
    {
        var projects = VisibleProjects();

        if (EnumText.TryParse<ProjectStatus>(query.Status, out var status))
        {
            projects = projects.Where(p => p.Status == status);
        }

        if (EnumText.TryParse<ResearchField>(query.ResearchField, out var field))
        {
            projects = projects.Where(p => p.Proposal!.ResearchField == field);
        }

        if (query.CallId is { } callId)
        {
            projects = projects.Where(p => p.Proposal!.CallId == callId);
        }

        if (query.OrgId is { } orgId)
        {
            projects = projects.Where(p => p.OrgId == orgId);
        }

        if (query.From is { } from)
        {
            projects = projects.Where(p => p.StartDate >= from);
        }

        if (query.To is { } to)
        {
            projects = projects.Where(p => p.StartDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            projects = projects.Where(p => p.ProjectCode.Contains(term) || p.Proposal!.Title.Contains(term));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("title", false) => projects.OrderBy(p => p.Proposal!.Title).ThenBy(p => p.ProjectId),
            ("title", true) => projects.OrderByDescending(p => p.Proposal!.Title).ThenBy(p => p.ProjectId),
            ("status", false) => projects.OrderBy(p => p.Status).ThenBy(p => p.ProjectId),
            ("status", true) => projects.OrderByDescending(p => p.Status).ThenBy(p => p.ProjectId),
            ("startdate", false) => projects.OrderBy(p => p.StartDate).ThenBy(p => p.ProjectId),
            ("startdate", true) => projects.OrderByDescending(p => p.StartDate).ThenBy(p => p.ProjectId),
            ("enddate", false) => projects.OrderBy(p => p.EndDate).ThenBy(p => p.ProjectId),
            ("enddate", true) => projects.OrderByDescending(p => p.EndDate).ThenBy(p => p.ProjectId),
            (_, true) => projects.OrderByDescending(p => p.ProjectCode),
            _ => projects.OrderBy(p => p.ProjectCode),
        };

        var page = await Rows(ordered).ToPagedResultAsync(query, ct);
        return PagedResult<ProjectSummaryResponse>.Create(
            page.Items.Select(ToSummary).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<ProjectDetailResponse> GetAsync(int projectId, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct))
        {
            throw new NotFoundException("Project", projectId);
        }

        var row = await Rows(VisibleProjects().Where(p => p.ProjectId == projectId)).SingleOrDefaultAsync(ct)
            ?? throw new ForbiddenException($"Project {projectId} is outside your scope.");
        var more = await db.Projects.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .Select(p => new { p.Proposal!.DurationMonths, p.Proposal.RequestedBudget, p.CancelReason })
            .SingleAsync(ct);
        var members = await db.ProposalMembers.AsNoTracking()
            .Where(m => m.ProposalId == row.ProposalId)
            .OrderByDescending(m => m.IsPi).ThenBy(m => m.ResearcherId)
            .Select(m => new ProjectMemberResponse(
                m.ResearcherId, m.Researcher!.FullName, m.Researcher.Email, m.Researcher.Organisation!.Code, m.IsPi))
            .ToListAsync(ct);

        return new ProjectDetailResponse(
            ToSummary(row), more.DurationMonths, more.RequestedBudget, more.CancelReason, members,
            await EvaluationAsync(projectId, ct));
    }

    /// <summary>SRS 4.4: RO and Admin all; Researcher and PI own; Committee own calls. Union over the caller's roles.</summary>
    private IQueryable<Project> VisibleProjects()
    {
        var projects = db.Projects.AsNoTracking();
        if (user.IsInRole(Roles.ResearchOffice) || user.IsInRole(Roles.Admin))
        {
            return projects;
        }

        var userId = user.UserId;
        var own = user.IsInRole(Roles.Researcher) || user.IsInRole(Roles.PrincipalInvestigator);
        var committee = user.IsInRole(Roles.Committee);

        return projects.Where(p =>
            (own && p.Proposal!.Members.Any(m => m.Researcher!.UserId == userId))
            || (committee && p.Proposal!.Call!.Committee.Any(c => c.UserId == userId)));
    }

    private sealed class ProjectRow
    {
        public int ProjectId { get; init; }
        public required string ProjectCode { get; init; }
        public int ProposalId { get; init; }
        public required string Title { get; init; }
        public int CallId { get; init; }
        public required string CallCode { get; init; }
        public int OrgId { get; init; }
        public required string OrgCode { get; init; }
        public string? PiName { get; init; }
        public ResearchField ResearchField { get; init; }
        public ProjectStatus Status { get; init; }
        public DateOnly StartDate { get; init; }
        public DateOnly EndDate { get; init; }
        public decimal ApprovedBudget { get; init; }
    }

    /// <summary>The PI and the approved budget are read from Proposal_Member and Decision (SRS 5.1 #09).</summary>
    private IQueryable<ProjectRow> Rows(IQueryable<Project> projects) =>
        projects.Select(p => new ProjectRow
        {
            ProjectId = p.ProjectId,
            ProjectCode = p.ProjectCode,
            ProposalId = p.ProposalId,
            Title = p.Proposal!.Title,
            CallId = p.Proposal.CallId,
            CallCode = p.Proposal.Call!.Code,
            OrgId = p.OrgId,
            OrgCode = p.Organisation!.Code,
            PiName = p.Proposal.Members.Where(m => m.IsPi).Select(m => m.Researcher!.FullName).FirstOrDefault(),
            ResearchField = p.Proposal.ResearchField,
            Status = p.Status,
            StartDate = p.StartDate,
            EndDate = p.EndDate,
            ApprovedBudget = db.Decisions
                .Where(d => d.ProposalId == p.ProposalId && d.Outcome == DecisionOutcome.Approved)
                .Select(d => d.ApprovedBudget)
                .FirstOrDefault() ?? 0m,
        });

    private static ProjectSummaryResponse ToSummary(ProjectRow r) => new(
        r.ProjectId, r.ProjectCode, r.ProposalId, r.Title, r.CallId, r.CallCode, r.OrgId, r.OrgCode, r.PiName,
        EnumText.ToApi(r.ResearchField), EnumText.ToApi(r.Status), r.StartDate, r.EndDate, r.ApprovedBudget);
}
