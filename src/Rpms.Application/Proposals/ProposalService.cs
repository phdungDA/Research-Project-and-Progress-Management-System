using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Contracts.Common;
using Rpms.Contracts.Proposals;
using Rpms.Domain;
using Rpms.Domain.Calls;
using Rpms.Domain.Enums;
using Rpms.Domain.Proposals;
using Rpms.Domain.Researchers;

namespace Rpms.Application.Proposals;

public sealed partial class ProposalService(
    IRpmsDbContext db,
    ICurrentUser user,
    IRecordAccessService access,
    IUserDirectory userDirectory,
    IStatusHistoryService history,
    IProposalXml proposalXml,
    TimeProvider clock) : IProposalService
{
    /// <summary>Vietnam has no daylight saving time, so a fixed offset is exact (BR-04).</summary>
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public async Task<PagedResult<ProposalSummaryResponse>> ListAsync(ProposalListQuery query, CancellationToken ct)
    {
        var proposals = VisibleProposals();

        if (EnumText.TryParse<ProposalStatus>(query.Status, out var status))
        {
            proposals = proposals.Where(p => p.Status == status);
        }

        if (EnumText.TryParse<ResearchField>(query.ResearchField, out var field))
        {
            proposals = proposals.Where(p => p.ResearchField == field);
        }

        if (query.CallId is { } callId)
        {
            proposals = proposals.Where(p => p.CallId == callId);
        }

        if (query.OrgId is { } orgId)
        {
            proposals = proposals.Where(p => p.OrgId == orgId);
        }

        if (query.From is { } from)
        {
            var fromUtc = StartOfDayUtc(from);
            proposals = proposals.Where(p => p.SubmittedAt >= fromUtc);
        }

        if (query.To is { } to)
        {
            var toUtc = StartOfDayUtc(to.AddDays(1));
            proposals = proposals.Where(p => p.SubmittedAt < toUtc);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            proposals = proposals.Where(p => p.Title.Contains(term));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("title", false) => proposals.OrderBy(p => p.Title).ThenBy(p => p.ProposalId),
            ("title", true) => proposals.OrderByDescending(p => p.Title).ThenBy(p => p.ProposalId),
            ("status", false) => proposals.OrderBy(p => p.Status).ThenBy(p => p.ProposalId),
            ("status", true) => proposals.OrderByDescending(p => p.Status).ThenBy(p => p.ProposalId),
            ("requestedbudget", false) => proposals.OrderBy(p => p.RequestedBudget).ThenBy(p => p.ProposalId),
            ("requestedbudget", true) => proposals.OrderByDescending(p => p.RequestedBudget).ThenBy(p => p.ProposalId),
            ("submittedat", false) => proposals.OrderBy(p => p.SubmittedAt).ThenBy(p => p.ProposalId),
            ("submittedat", true) => proposals.OrderByDescending(p => p.SubmittedAt).ThenBy(p => p.ProposalId),
            ("createdat", false) => proposals.OrderBy(p => p.CreatedAt).ThenBy(p => p.ProposalId),
            ("createdat", true) => proposals.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.ProposalId),
            ("updatedat", false) => proposals.OrderBy(p => p.UpdatedAt).ThenBy(p => p.ProposalId),
            ("updatedat", true) => proposals.OrderByDescending(p => p.UpdatedAt).ThenBy(p => p.ProposalId),
            (_, true) => proposals.OrderByDescending(p => p.ProposalId),
            _ => proposals.OrderBy(p => p.ProposalId),
        };

        var page = await ordered
            .Select(p => new ProposalRow
            {
                ProposalId = p.ProposalId,
                Title = p.Title,
                CallId = p.CallId,
                CallCode = p.Call!.Code,
                OrgCode = p.Organisation!.Code,
                PiName = p.Members.Where(m => m.IsPi).Select(m => m.Researcher!.FullName).FirstOrDefault(),
                ResearchField = p.ResearchField,
                Status = p.Status,
                RoundNo = p.RoundNo,
                RequestedBudget = p.RequestedBudget,
                SubmittedAt = p.SubmittedAt,
                CreatedAt = p.CreatedAt,
            })
            .ToPagedResultAsync(query, ct);

        return PagedResult<ProposalSummaryResponse>.Create(
            page.Items.Select(r => new ProposalSummaryResponse(
                r.ProposalId, r.Title, r.CallId, r.CallCode, r.OrgCode, r.PiName, EnumText.ToApi(r.ResearchField),
                EnumText.ToApi(r.Status), r.RoundNo, r.RequestedBudget, r.SubmittedAt, r.CreatedAt)).ToList(),
            page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<ProposalDetailResponse> GetAsync(int proposalId, CancellationToken ct)
    {
        if (!await db.Proposals.AnyAsync(p => p.ProposalId == proposalId, ct))
        {
            throw new NotFoundException("Proposal", proposalId);
        }

        if (!await VisibleProposals().AnyAsync(p => p.ProposalId == proposalId, ct))
        {
            throw new ForbiddenException($"Proposal {proposalId} is outside your scope.");
        }

        return await LoadDetailAsync(proposalId, ct);
    }

    public async Task<ProposalDetailResponse> CreateAsync(CreateProposalRequest request, CancellationToken ct)
    {
        var creatorId = await access.GetCurrentResearcherIdAsync(ct)
            ?? throw new ForbiddenException("Your account has no researcher profile, so it cannot own a proposal.");
        var creator = await db.Researchers.AsNoTracking().SingleAsync(r => r.ResearcherId == creatorId, ct);

        var call = await db.Calls.AsNoTracking().SingleOrDefaultAsync(c => c.CallId == request.CallId, ct)
            ?? throw Invalid("CallId", $"Call {request.CallId} does not exist.");
        if (call.Status != CallStatus.Published)
        {
            throw new StateTransitionException(
                $"Call {call.Code} is {EnumText.ToApi(call.Status)}; proposals can only be created in a PUBLISHED call.");
        }

        var pi = await ResolvePiAsync(creator, request.PiResearcherId, ct);

        var proposal = NewDraft(call.CallId, pi.OrgId, request);
        proposal.Members = [new ProposalMember { ResearcherId = pi.ResearcherId, IsPi = true }];
        if (pi.ResearcherId != creator.ResearcherId)
        {
            proposal.Members.Add(new ProposalMember { ResearcherId = creator.ResearcherId, IsPi = false });
        }

        await SaveNewAsync(proposal, "Created", ct);
        return await LoadDetailAsync(proposal.ProposalId, ct);
    }

    private Proposal NewDraft(int callId, int orgId, CreateProposalRequest content)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return new Proposal
        {
            CallId = callId,
            OrgId = orgId,
            Title = content.Title.Trim(),
            ResearchField = ParseField(content.ResearchField),
            DurationMonths = content.DurationMonths,
            RequestedBudget = content.BudgetItems.Sum(i => i.Amount),
            Status = ProposalStatus.Draft,
            RoundNo = 1,
            CreatedAt = now,
            UpdatedAt = now,
            Keywords = content.Keywords.Select(k => new ProposalKeyword { Keyword = k.Trim() }).ToList(),
            Milestones = content.Milestones
                .Select(m => new ProposalMilestone { Code = m.Code, Title = m.Title.Trim(), TargetMonth = m.TargetMonth })
                .ToList(),
            BudgetItems = content.BudgetItems
                .Select(i => new ProposalBudgetItem { Category = ParseCategory(i.Category), Amount = i.Amount })
                .ToList(),
        };
    }

    /// <summary>The proposal id is only known after the first save, so the history row needs a transaction.</summary>
    private async Task SaveNewAsync(Proposal proposal, string note, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Proposals.Add(proposal);
        await db.SaveChangesAsync(ct);
        history.Record<ProposalStatus>(WorkflowEntityType.Proposal, proposal.ProposalId, null, ProposalStatus.Draft, note);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<ProposalDetailResponse> UpdateAsync(int proposalId, UpdateProposalRequest request, CancellationToken ct)
    {
        var proposal = await FindAsync(proposalId, ct);
        await access.EnsureProposalMemberAsync(proposalId, ct);
        EnsureEditable(proposal);
        if (!proposal.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            throw new StateTransitionException(
                "The proposal was changed by someone else. Reload it and try again.", ErrorCodes.ConcurrencyConflict);
        }

        proposal.Title = request.Title.Trim();
        proposal.ResearchField = ParseField(request.ResearchField);
        proposal.DurationMonths = request.DurationMonths;
        proposal.RequestedBudget = request.BudgetItems.Sum(i => i.Amount);
        proposal.UpdatedAt = clock.GetUtcNow().UtcDateTime; // also bumps row_version when only child rows change

        // One query per child table (no cartesian product); EF attaches the rows to the proposal.
        await db.ProposalKeywords.Where(x => x.ProposalId == proposalId).LoadAsync(ct);
        await db.ProposalMilestones.Where(x => x.ProposalId == proposalId).LoadAsync(ct);
        await db.ProposalBudgetItems.Where(x => x.ProposalId == proposalId).LoadAsync(ct);

        // Diff the child rows: their keys include the value itself, so they cannot be removed and re-added in one save.
        Merge(proposal.Keywords, request.Keywords.Select(k => k.Trim()),
            e => e.Keyword.ToUpperInvariant(), k => k.ToUpperInvariant(),
            k => new ProposalKeyword { ProposalId = proposalId, Keyword = k },
            (_, _) => { });
        Merge(proposal.Milestones, request.Milestones,
            e => e.Code, m => m.Code,
            m => new ProposalMilestone { ProposalId = proposalId, Code = m.Code, Title = m.Title.Trim(), TargetMonth = m.TargetMonth },
            (e, m) =>
            {
                e.Title = m.Title.Trim();
                e.TargetMonth = m.TargetMonth;
            });
        Merge(proposal.BudgetItems, request.BudgetItems,
            e => e.Category, i => ParseCategory(i.Category),
            i => new ProposalBudgetItem { ProposalId = proposalId, Category = ParseCategory(i.Category), Amount = i.Amount },
            (e, i) => e.Amount = i.Amount);

        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(proposalId, ct);
    }

    public async Task DeleteAsync(int proposalId, CancellationToken ct)
    {
        var proposal = await FindAsync(proposalId, ct);
        await access.EnsureProposalPiAsync(proposalId, ct);
        if (proposal.Status != ProposalStatus.Draft)
        {
            throw new StateTransitionException($"Proposal {proposalId} is {EnumText.ToApi(proposal.Status)}; only a DRAFT can be deleted.");
        }

        db.Proposals.Remove(proposal); // members, keywords, milestones and budget items cascade
        await db.SaveChangesAsync(ct);
    }

    public async Task<ProposalDetailResponse> ReplaceMembersAsync(int proposalId, ReplaceMembersRequest request, CancellationToken ct)
    {
        var proposal = await db.Proposals.Include(p => p.Members).SingleOrDefaultAsync(p => p.ProposalId == proposalId, ct)
            ?? throw new NotFoundException("Proposal", proposalId);
        await access.EnsureProposalPiAsync(proposalId, ct);
        EnsureEditable(proposal);

        var ids = request.Members.Select(m => m.ResearcherId).ToList();
        var researchers = await db.Researchers.AsNoTracking().Where(r => ids.Contains(r.ResearcherId)).ToListAsync(ct);
        var unknown = ids.Except(researchers.Select(r => r.ResearcherId)).ToList();
        if (unknown.Count > 0)
        {
            throw Invalid("Members", $"Researchers {string.Join(", ", unknown)} do not exist.");
        }

        // BR-02, role first (TC-24): nobody without ROLE_PI may carry is_pi, whatever else is wrong with the list.
        var currentPi = proposal.Members.Single(m => m.IsPi).ResearcherId;
        var requestedPis = request.Members.Where(m => m.IsPi).Select(m => m.ResearcherId).ToList();
        foreach (var id in requestedPis.Where(id => id != currentPi))
        {
            await EnsureHoldsPiRoleAsync(researchers.Single(r => r.ResearcherId == id), ct);
        }

        if (requestedPis.Count != 1 || requestedPis[0] != currentPi)
        {
            throw new BusinessRuleException(ErrorCodes.PiRequiredSingle,
                "A proposal has exactly 1 PI; the PI cannot be removed or replaced and a second PI cannot be added.");
        }

        Merge(proposal.Members, request.Members,
            e => e.ResearcherId, m => m.ResearcherId,
            m => new ProposalMember { ProposalId = proposalId, ResearcherId = m.ResearcherId, IsPi = false },
            (_, _) => { });
        proposal.UpdatedAt = clock.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(proposalId, ct);
    }

    public async Task<ProposalDetailResponse> SubmitAsync(int proposalId, CancellationToken ct)
    {
        var proposal = await db.Proposals.Include(p => p.Call).SingleOrDefaultAsync(p => p.ProposalId == proposalId, ct)
            ?? throw new NotFoundException("Proposal", proposalId);
        await db.ProposalMembers.Include(m => m.Researcher).Where(m => m.ProposalId == proposalId).LoadAsync(ct);
        await db.ProposalBudgetItems.Where(x => x.ProposalId == proposalId).LoadAsync(ct);

        // BR-02 first: without a PI nobody passes the "is the PI" check, and TC-04 expects ERR_PI_REQUIRED_SINGLE.
        var pis = proposal.Members.Where(m => m.IsPi).ToList();
        if (pis.Count != 1)
        {
            await access.EnsureProposalMemberAsync(proposalId, ct);
            throw new BusinessRuleException(ErrorCodes.PiRequiredSingle, "A proposal needs exactly 1 PI before it can be submitted.");
        }

        await access.EnsureProposalPiAsync(proposalId, ct);

        if (proposal.Status is not (ProposalStatus.Draft or ProposalStatus.RevisionRequired))
        {
            throw new StateTransitionException(
                $"Proposal {proposalId} is {EnumText.ToApi(proposal.Status)}; only DRAFT or REVISION_REQUIRED can be submitted.");
        }

        var firstSubmission = proposal.Status == ProposalStatus.Draft;
        if (firstSubmission)
        {
            EnsureWithinCallWindow(proposal.Call!);
        }

        await EnsureHoldsPiRoleAsync(pis[0].Researcher!, ct);

        var maximum = proposal.Call!.MaxBudget;
        if (proposal.RequestedBudget != proposal.BudgetItems.Sum(i => i.Amount) || proposal.RequestedBudget > maximum)
        {
            throw new BusinessRuleException(ErrorCodes.BudgetExceeded,
                $"The requested budget {proposal.RequestedBudget:0.##} must equal the sum of the items and not exceed the call maximum {maximum:0.##}.");
        }

        var from = proposal.Status;
        if (!firstSubmission)
        {
            proposal.RoundNo++;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        proposal.Status = ProposalStatus.Submitted;
        proposal.SubmittedAt = now;
        proposal.UpdatedAt = now;
        history.Record<ProposalStatus>(WorkflowEntityType.Proposal, proposalId, from, ProposalStatus.Submitted);
        await db.SaveChangesAsync(ct);

        return await LoadDetailAsync(proposalId, ct);
    }

    public async Task<ProposalDetailResponse> CancelAsync(int proposalId, CancellationToken ct)
    {
        var proposal = await FindAsync(proposalId, ct);
        await access.EnsureProposalPiAsync(proposalId, ct);
        // SRS 2.2: before peer review starts, or instead of resubmitting after REVISION_REQUIRED.
        if (proposal.Status is not (ProposalStatus.Draft or ProposalStatus.Submitted or ProposalStatus.RevisionRequired))
        {
            throw new StateTransitionException(
                $"Proposal {proposalId} is {EnumText.ToApi(proposal.Status)}; only DRAFT, SUBMITTED or REVISION_REQUIRED can be withdrawn.");
        }

        history.Record<ProposalStatus>(WorkflowEntityType.Proposal, proposalId, proposal.Status, ProposalStatus.Cancelled);
        proposal.Status = ProposalStatus.Cancelled;
        proposal.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        return await LoadDetailAsync(proposalId, ct);
    }

    private sealed class ProposalRow
    {
        public int ProposalId { get; init; }
        public required string Title { get; init; }
        public int CallId { get; init; }
        public required string CallCode { get; init; }
        public required string OrgCode { get; init; }
        public string? PiName { get; init; }
        public ResearchField ResearchField { get; init; }
        public ProposalStatus Status { get; init; }
        public int RoundNo { get; init; }
        public decimal RequestedBudget { get; init; }
        public DateTime? SubmittedAt { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    /// <summary>Union of the scopes of the caller's roles (SRS 4.4).</summary>
    private IQueryable<Proposal> VisibleProposals()
    {
        var proposals = db.Proposals.AsNoTracking();
        if (user.IsInRole(Roles.ResearchOffice) || user.IsInRole(Roles.Admin))
        {
            return proposals;
        }

        var userId = user.UserId;
        var own = user.IsInRole(Roles.Researcher) || user.IsInRole(Roles.PrincipalInvestigator);
        var committee = user.IsInRole(Roles.Committee);
        var reviewer = user.IsInRole(Roles.Reviewer);

        return proposals.Where(p =>
            (own && p.Members.Any(m => m.Researcher!.UserId == userId))
            || (committee && p.Call!.Committee.Any(c => c.UserId == userId))
            || (reviewer && db.Reviews.Any(r => r.ProposalId == p.ProposalId
                                                && r.Status != ReviewStatus.Declined
                                                && r.CoiConfirmedAt != null
                                                && r.Reviewer!.Researcher!.UserId == userId)));
    }

    /// <summary>A creator with ROLE_PI is the PI; anyone else must choose one (SRS 2.3).</summary>
    private async Task<Researcher> ResolvePiAsync(Researcher creator, int? piResearcherId, CancellationToken ct)
    {
        if (user.IsInRole(Roles.PrincipalInvestigator))
        {
            if (piResearcherId is { } other && other != creator.ResearcherId)
            {
                throw Invalid("PiResearcherId", "You hold ROLE_PI, so you are the PI of the proposals you create.");
            }

            return creator;
        }

        if (piResearcherId is not { } id)
        {
            throw new BusinessRuleException(ErrorCodes.PiRequiredSingle, "Choose a PI who holds ROLE_PI.");
        }

        var pi = await db.Researchers.AsNoTracking().SingleOrDefaultAsync(r => r.ResearcherId == id, ct)
            ?? throw Invalid("PiResearcherId", $"Researcher {id} does not exist.");
        await EnsureHoldsPiRoleAsync(pi, ct);
        return pi;
    }

    private async Task EnsureHoldsPiRoleAsync(Researcher researcher, CancellationToken ct)
    {
        var holds = researcher.UserId is { } userId
                    && (await userDirectory.GetUserIdsInRoleAsync([userId], Roles.PrincipalInvestigator, ct)).Contains(userId);
        if (!holds)
        {
            throw new BusinessRuleException(ErrorCodes.PiRoleRequired, $"{researcher.FullName} has no account with ROLE_PI.");
        }
    }

    private void EnsureWithinCallWindow(Call call)
    {
        if (call.Status != CallStatus.Published)
        {
            throw new StateTransitionException($"Call {call.Code} is {EnumText.ToApi(call.Status)}; it no longer accepts first submissions.");
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(VietnamOffset).DateTime);
        if (today < call.OpenDate || today > call.CloseDate)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidDateRange,
                $"Call {call.Code} accepts submissions from {call.OpenDate:yyyy-MM-dd} to {call.CloseDate:yyyy-MM-dd} (Vietnam time).");
        }
    }

    private static DateTime StartOfDayUtc(DateOnly vietnamDate) =>
        new DateTimeOffset(vietnamDate.ToDateTime(TimeOnly.MinValue), VietnamOffset).UtcDateTime;

    private static ResearchField ParseField(string text) =>
        EnumText.TryParse<ResearchField>(text, out var value) ? value : throw Invalid("ResearchField", "Unknown research field.");

    private static BudgetCategory ParseCategory(string text) =>
        EnumText.TryParse<BudgetCategory>(text, out var value) ? value : throw Invalid("BudgetItems", "Unknown budget category.");

    private static void Merge<TEntity, TItem, TKey>(
        List<TEntity> existing,
        IEnumerable<TItem> wanted,
        Func<TEntity, TKey> entityKey,
        Func<TItem, TKey> itemKey,
        Func<TItem, TEntity> create,
        Action<TEntity, TItem> update)
        where TKey : notnull
    {
        var byKey = wanted.ToDictionary(itemKey);
        existing.RemoveAll(e => !byKey.ContainsKey(entityKey(e)));
        foreach (var entity in existing)
        {
            var key = entityKey(entity);
            update(entity, byKey[key]);
            byKey.Remove(key);
        }

        existing.AddRange(byKey.Values.Select(create));
    }

    private static void EnsureEditable(Proposal proposal)
    {
        if (proposal.Status is not (ProposalStatus.Draft or ProposalStatus.RevisionRequired))
        {
            throw new StateTransitionException(
                $"Proposal {proposal.ProposalId} is {EnumText.ToApi(proposal.Status)}; it can only be changed while DRAFT or REVISION_REQUIRED.");
        }
    }

    private async Task<Proposal> FindAsync(int proposalId, CancellationToken ct) =>
        await db.Proposals.SingleOrDefaultAsync(p => p.ProposalId == proposalId, ct)
        ?? throw new NotFoundException("Proposal", proposalId);

    private static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);

    private async Task<ProposalDetailResponse> LoadDetailAsync(int proposalId, CancellationToken ct)
    {
        var p = await db.Proposals.AsNoTracking()
            .Include(x => x.Call).Include(x => x.Organisation)
            .SingleAsync(x => x.ProposalId == proposalId, ct);
        var members = await db.ProposalMembers.AsNoTracking()
            .Where(m => m.ProposalId == proposalId)
            .OrderByDescending(m => m.IsPi).ThenBy(m => m.ResearcherId)
            .Select(m => new ProposalMemberResponse(
                m.ResearcherId, m.Researcher!.FullName, m.Researcher.Email, m.Researcher.Organisation!.Code, m.IsPi))
            .ToListAsync(ct);
        var keywords = await db.ProposalKeywords.AsNoTracking()
            .Where(k => k.ProposalId == proposalId).OrderBy(k => k.Keyword).Select(k => k.Keyword)
            .ToListAsync(ct);
        var milestones = await db.ProposalMilestones.AsNoTracking()
            .Where(m => m.ProposalId == proposalId).OrderBy(m => m.TargetMonth).ThenBy(m => m.Code)
            .Select(m => new ProposalMilestoneDto(m.Code, m.Title, m.TargetMonth))
            .ToListAsync(ct);
        var budgetItems = await db.ProposalBudgetItems.AsNoTracking()
            .Where(i => i.ProposalId == proposalId).OrderBy(i => i.Category)
            .ToListAsync(ct);

        return new ProposalDetailResponse(
            p.ProposalId, p.CallId, p.Call!.Code, p.Call.Title, p.OrgId, p.Organisation!.Code, p.Title,
            EnumText.ToApi(p.ResearchField), p.DurationMonths, p.RequestedBudget, EnumText.ToApi(p.Status), p.RoundNo,
            p.SubmittedAt, p.CreatedAt, p.UpdatedAt, p.RowVersion,
            members,
            keywords,
            milestones,
            budgetItems.Select(i => new ProposalBudgetItemDto(EnumText.ToApi(i.Category), i.Amount)).ToList());
    }
}
