using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Contracts.Decisions;
using Rpms.Domain;
using Rpms.Domain.Budgets;
using Rpms.Domain.Decisions;
using Rpms.Domain.Enums;
using Rpms.Domain.Milestones;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;

namespace Rpms.Application.Decisions;

public sealed class DecisionService(
    IRpmsDbContext db,
    ICurrentUser user,
    IRecordAccessService access,
    IStatusHistoryService history,
    TimeProvider clock) : IDecisionService
{
    private const int MinSubmittedReviews = 2;

    // ---- issue ----

    public async Task<DecisionResponse> CreateAsync(int proposalId, DecisionRequest request, CancellationToken ct)
    {
        var proposal = await db.Proposals.SingleOrDefaultAsync(p => p.ProposalId == proposalId, ct)
            ?? throw new NotFoundException("Proposal", proposalId);
        await EnsureAuthorisedAsync(proposalId, ct);
        if (proposal.Status != ProposalStatus.UnderReview)
        {
            throw new StateTransitionException(
                $"Proposal {proposalId} is {EnumText.ToApi(proposal.Status)}; a decision is issued while UNDER_REVIEW.");
        }

        await EnsureReviewsCompleteAsync(proposal, ct);

        var outcome = EnumText.TryParse<DecisionOutcome>(request.Outcome, out var parsed)
            ? parsed
            : throw Invalid("Outcome", "Unknown outcome.");
        var approved = outcome == DecisionOutcome.Approved;
        if (approved && request.ApprovedBudget > proposal.RequestedBudget)
        {
            throw new BusinessRuleException(ErrorCodes.BudgetExceeded,
                $"The approved budget must not exceed the requested budget {proposal.RequestedBudget:0.##}.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var status = outcome switch
        {
            DecisionOutcome.Approved => ProposalStatus.Approved,
            DecisionOutcome.Rejected => ProposalStatus.Rejected,
            _ => ProposalStatus.RevisionRequired,
        };

        // The decision, the project with its milestones and budget, and the history: all or nothing.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // The proposal is saved first: a second decision made at the same moment then fails on row_version (409).
        history.Record<ProposalStatus>(WorkflowEntityType.Proposal, proposalId, proposal.Status, status);
        proposal.Status = status;
        proposal.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        var decision = new Decision
        {
            ProposalId = proposalId,
            RoundNo = proposal.RoundNo,
            CommitteeUserId = user.UserId,
            Outcome = outcome,
            ApprovedBudget = request.ApprovedBudget,
            ProjectStartDate = request.StartDate,
            Rationale = string.IsNullOrWhiteSpace(request.Rationale) ? null : request.Rationale.Trim(),
            DecidedAt = now,
        };
        db.Decisions.Add(decision);
        await db.SaveChangesAsync(ct);

        int? projectId = approved
            ? await CreateProjectAsync(proposal, request.StartDate!.Value, request.ApprovedBudget!.Value, ct)
            : null;

        await transaction.CommitAsync(ct);
        return ToResponse(decision, await NameOfAsync(decision.CommitteeUserId, ct), projectId);
    }

    /// <summary>BR-05: on the committee of the call and not a member of the proposal.</summary>
    private async Task EnsureAuthorisedAsync(int proposalId, CancellationToken ct)
    {
        await access.EnsureProposalCommitteeAsync(proposalId, ct);
        if (await access.IsProposalMemberAsync(proposalId, ct))
        {
            throw new ForbiddenException(
                "A member of the proposal cannot decide on it.", ErrorCodes.CommitteeUnauthorized);
        }
    }

    /// <summary>BR-08: at least 2 submitted reviews in the current round and none still assigned.</summary>
    private async Task EnsureReviewsCompleteAsync(Proposal proposal, CancellationToken ct)
    {
        var statuses = await db.Reviews
            .Where(r => r.ProposalId == proposal.ProposalId && r.RoundNo == proposal.RoundNo)
            .Select(r => r.Status)
            .ToListAsync(ct);
        if (statuses.Count(s => s == ReviewStatus.Submitted) < MinSubmittedReviews || statuses.Contains(ReviewStatus.Assigned))
        {
            throw new BusinessRuleException(ErrorCodes.ReviewsIncomplete,
                $"Round {proposal.RoundNo} needs at least {MinSubmittedReviews} submitted reviews and no open review.");
        }
    }

    /// <summary>SRS 5.1 #09 and 5.2: the project copies the milestone plan and the scaled budget of the proposal.</summary>
    private async Task<int> CreateProjectAsync(Proposal proposal, DateOnly startDate, decimal approvedBudget, CancellationToken ct)
    {
        var endDate = ProjectPlan.EndDate(startDate, proposal.DurationMonths);
        var project = new Project
        {
            ProposalId = proposal.ProposalId,
            OrgId = proposal.OrgId,
            ProjectCode = await NextProjectCodeAsync(startDate.Year, ct),
            StartDate = startDate,
            EndDate = endDate,
            Status = ProjectStatus.Active,
        };
        db.Projects.Add(project);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another approval took the same project code at the same moment; nothing is kept.
            throw new StateTransitionException(
                "Another project was created at the same time. Send the decision again.", ErrorCodes.ConcurrencyConflict);
        }

        var milestones = await db.ProposalMilestones.AsNoTracking()
            .Where(m => m.ProposalId == proposal.ProposalId).ToListAsync(ct);
        db.Milestones.AddRange(milestones.Select(m => new Milestone
        {
            ProjectId = project.ProjectId,
            Code = m.Code,
            Title = m.Title,
            DueDate = ProjectPlan.MilestoneDueDate(startDate, m.TargetMonth, endDate),
            Status = MilestoneStatus.Planned,
        }));

        var items = await db.ProposalBudgetItems.AsNoTracking()
            .Where(i => i.ProposalId == proposal.ProposalId)
            .ToListAsync(ct);
        db.Budgets.AddRange(ProjectPlan.ScaleBudget(items.Select(i => (i.Category, i.Amount)).ToList(), approvedBudget)
            .Select(l => new Budget { ProjectId = project.ProjectId, Category = l.Category, PlannedAmount = l.Amount }));

        history.Record<ProjectStatus>(WorkflowEntityType.Project, project.ProjectId, null, ProjectStatus.Active);
        await db.SaveChangesAsync(ct);
        return project.ProjectId;
    }

    /// <summary>RPMS-YYYY-NNN, numbered per start year.</summary>
    private async Task<string> NextProjectCodeAsync(int year, CancellationToken ct)
    {
        var prefix = $"RPMS-{year}-";
        var codes = await db.Projects.Where(p => p.ProjectCode.StartsWith(prefix)).Select(p => p.ProjectCode).ToListAsync(ct);
        var last = codes.Select(c => int.TryParse(c.AsSpan(prefix.Length), out var number) ? number : 0)
            .DefaultIfEmpty(0).Max();
        return $"{prefix}{last + 1:000}";
    }

    // ---- read ----

    public async Task<ProposalDecisionsResponse> GetAsync(int proposalId, CancellationToken ct)
    {
        var proposal = await db.Proposals.AsNoTracking().SingleOrDefaultAsync(p => p.ProposalId == proposalId, ct)
            ?? throw new NotFoundException("Proposal", proposalId);

        // SRS 4.4 and 7.2: RO and the committee of the call see everything, but a committee user who is a member of the
        // proposal gets no committee view; the PI sees decided rounds without reviewer names; the Admin reads decisions
        // and average scores, not the individual reviews.
        var full = user.IsInRole(Roles.ResearchOffice)
                   || (user.IsInRole(Roles.Committee)
                       && await access.IsProposalCommitteeAsync(proposalId, ct)
                       && !await access.IsProposalMemberAsync(proposalId, ct));
        var asPi = user.IsInRole(Roles.PrincipalInvestigator) && await access.IsProposalPiAsync(proposalId, ct);
        var asAdmin = user.IsInRole(Roles.Admin);
        if (!full && !asPi && !asAdmin)
        {
            throw new ForbiddenException($"The decisions of proposal {proposalId} are outside your scope.");
        }

        var reviews = await db.Reviews.AsNoTracking()
            .Where(r => r.ProposalId == proposalId)
            .OrderBy(r => r.ReviewId)
            .Select(r => new
            {
                r.ReviewId,
                r.RoundNo,
                r.ReviewerId,
                ReviewerName = r.Reviewer!.Researcher!.FullName,
                r.Status,
                r.TotalScore,
                r.Recommendation,
            })
            .ToListAsync(ct);
        var decisions = await db.Decisions.AsNoTracking().Where(d => d.ProposalId == proposalId).ToListAsync(ct);
        var projectId = await db.Projects.Where(p => p.ProposalId == proposalId)
            .Select(p => (int?)p.ProjectId).SingleOrDefaultAsync(ct);

        var rounds = new List<DecisionRoundResponse>();
        foreach (var round in reviews.Select(r => r.RoundNo).Concat(decisions.Select(d => d.RoundNo)).Distinct().Order())
        {
            var decision = decisions.SingleOrDefault(d => d.RoundNo == round);
            if (!full && !asAdmin && decision is null)
            {
                continue;
            }

            var submitted = reviews.Where(r => r.RoundNo == round && r.Status == ReviewStatus.Submitted).ToList();
            var visible = full ? reviews.Where(r => r.RoundNo == round)
                : asPi && decision is not null ? submitted
                : [];
            rounds.Add(new DecisionRoundResponse(
                round,
                submitted.Count == 0 ? null : Math.Round(submitted.Average(r => r.TotalScore!.Value), 2, MidpointRounding.AwayFromZero),
                visible.Select(r => new RoundReviewResponse(
                    r.ReviewId,
                    full ? r.ReviewerId : null,
                    full ? r.ReviewerName : null,
                    EnumText.ToApi(r.Status),
                    r.TotalScore,
                    r.Status == ReviewStatus.Submitted && r.Recommendation is { } value ? EnumText.ToApi(value) : null)).ToList(),
                decision is null ? null : ToResponse(
                    decision,
                    await NameOfAsync(decision.CommitteeUserId, ct),
                    decision.Outcome == DecisionOutcome.Approved ? projectId : null)));
        }

        return new ProposalDecisionsResponse(
            proposalId, proposal.Title, EnumText.ToApi(proposal.Status), proposal.RoundNo, proposal.DurationMonths,
            proposal.RequestedBudget, rounds);
    }

    private Task<string?> NameOfAsync(int userId, CancellationToken ct) =>
        db.Researchers.Where(r => r.UserId == userId).Select(r => (string?)r.FullName).SingleOrDefaultAsync(ct);

    private static DecisionResponse ToResponse(Decision d, string? committeeName, int? projectId) => new(
        d.DecisionId, d.ProposalId, d.RoundNo, EnumText.ToApi(d.Outcome), d.ApprovedBudget, d.ProjectStartDate,
        d.Rationale, d.CommitteeUserId, committeeName, d.DecidedAt, projectId);

    private static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);
}
