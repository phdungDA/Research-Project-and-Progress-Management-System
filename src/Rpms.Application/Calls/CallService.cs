using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Domain;
using Rpms.Domain.Calls;
using Rpms.Domain.Enums;

namespace Rpms.Application.Calls;

public sealed class CallService(
    IRpmsDbContext db,
    ICurrentUser user,
    IUserDirectory userDirectory,
    IStatusHistoryService history,
    TimeProvider clock) : ICallService
{
    public async Task<PagedResult<CallSummaryResponse>> ListAsync(CallListQuery query, CancellationToken ct)
    {
        var calls = VisibleCalls();

        if (EnumText.TryParse<CallStatus>(query.Status, out var status))
        {
            calls = calls.Where(c => c.Status == status);
        }

        if (query.FiscalYear is { } year)
        {
            calls = calls.Where(c => c.FiscalYear == year);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            calls = calls.Where(c => c.Code.Contains(term) || c.Title.Contains(term));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("code", false) => calls.OrderBy(c => c.Code),
            ("code", true) => calls.OrderByDescending(c => c.Code),
            ("title", false) => calls.OrderBy(c => c.Title),
            ("title", true) => calls.OrderByDescending(c => c.Title),
            ("fiscalyear", false) => calls.OrderBy(c => c.FiscalYear),
            ("fiscalyear", true) => calls.OrderByDescending(c => c.FiscalYear),
            ("opendate", false) => calls.OrderBy(c => c.OpenDate),
            ("opendate", true) => calls.OrderByDescending(c => c.OpenDate),
            ("closedate", false) => calls.OrderBy(c => c.CloseDate),
            ("closedate", true) => calls.OrderByDescending(c => c.CloseDate),
            ("maxbudget", false) => calls.OrderBy(c => c.MaxBudget),
            ("maxbudget", true) => calls.OrderByDescending(c => c.MaxBudget),
            ("status", false) => calls.OrderBy(c => c.Status),
            ("status", true) => calls.OrderByDescending(c => c.Status),
            ("createdat", false) => calls.OrderBy(c => c.CreatedAt),
            ("createdat", true) => calls.OrderByDescending(c => c.CreatedAt),
            (_, true) => calls.OrderByDescending(c => c.CallId),
            _ => calls.OrderBy(c => c.CallId),
        };

        var page = await ordered
            .Select(c => new CallRow(c.CallId, c.Code, c.Title, c.FiscalYear, c.OpenDate, c.CloseDate, c.MaxBudget, c.Status, c.CreatedAt))
            .ToPagedResultAsync(query, ct);

        return PagedResult<CallSummaryResponse>.Create(
            page.Items.Select(r => new CallSummaryResponse(
                r.CallId, r.Code, r.Title, r.FiscalYear, r.OpenDate, r.CloseDate, r.MaxBudget, EnumText.ToApi(r.Status), r.CreatedAt)).ToList(),
            page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<CallDetailResponse> GetAsync(int callId, CancellationToken ct)
    {
        if (!await db.Calls.AnyAsync(c => c.CallId == callId, ct))
        {
            throw new NotFoundException("Call", callId);
        }

        if (!await VisibleCalls().AnyAsync(c => c.CallId == callId, ct))
        {
            throw new ForbiddenException($"Call {callId} is outside your scope.");
        }

        return await LoadDetailAsync(callId, ct);
    }

    public async Task<CallDetailResponse> CreateAsync(CallRequest request, CancellationToken ct)
    {
        EnsureDateRange(request);
        await EnsureCodeFreeAsync(request.Code, exceptCallId: null, ct);

        var call = new Call
        {
            Code = request.Code,
            Title = request.Title.Trim(),
            FiscalYear = request.FiscalYear,
            OpenDate = request.OpenDate,
            CloseDate = request.CloseDate,
            MaxBudget = request.MaxBudget,
            Status = CallStatus.Draft,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };

        // The call id is only known after the first save, so the history row needs a transaction.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Calls.Add(call);
        await db.SaveChangesAsync(ct);
        history.Record<CallStatus>(WorkflowEntityType.Call, call.CallId, null, CallStatus.Draft, "Created");
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return await LoadDetailAsync(call.CallId, ct);
    }

    public async Task<CallDetailResponse> UpdateAsync(int callId, CallRequest request, CancellationToken ct)
    {
        var call = await FindAsync(callId, ct);
        EnsureDraft(call, "edited");
        EnsureDateRange(request);
        await EnsureCodeFreeAsync(request.Code, callId, ct);

        call.Code = request.Code;
        call.Title = request.Title.Trim();
        call.FiscalYear = request.FiscalYear;
        call.OpenDate = request.OpenDate;
        call.CloseDate = request.CloseDate;
        call.MaxBudget = request.MaxBudget;
        await db.SaveChangesAsync(ct);

        return await LoadDetailAsync(callId, ct);
    }

    public async Task DeleteAsync(int callId, CancellationToken ct)
    {
        var call = await FindAsync(callId, ct);
        EnsureDraft(call, "deleted");

        db.Calls.Remove(call); // criteria and committee cascade (RpmsDbContext)
        await db.SaveChangesAsync(ct);
    }

    public async Task<CallDetailResponse> ReplaceCriteriaAsync(int callId, ReplaceCriteriaRequest request, CancellationToken ct)
    {
        var call = await FindAsync(callId, ct);
        EnsureDraft(call, "have its criteria changed");

        db.Criteria.RemoveRange(await db.Criteria.Where(c => c.CallId == callId).ToListAsync(ct));
        db.Criteria.AddRange(request.Criteria.Select(c => new Criterion
        {
            CallId = callId,
            Name = c.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(c.Description) ? null : c.Description.Trim(),
            WeightPercent = c.WeightPercent,
            MaxScore = c.MaxScore,
        }));
        await db.SaveChangesAsync(ct);

        return await LoadDetailAsync(callId, ct);
    }

    public async Task<CallDetailResponse> ReplaceCommitteeAsync(int callId, ReplaceCommitteeRequest request, CancellationToken ct)
    {
        var call = await FindAsync(callId, ct);
        if (call.Status == CallStatus.Closed)
        {
            throw new StateTransitionException($"Call {callId} is CLOSED; its committee can only be changed while DRAFT or PUBLISHED.");
        }

        var committeeIds = await userDirectory.GetUserIdsInRoleAsync(request.UserIds.ToList(), Roles.Committee, ct);
        var invalid = request.UserIds.Where(id => !committeeIds.Contains(id)).ToList();
        if (invalid.Count > 0)
        {
            throw new ValidationException([new ValidationFailure("UserIds",
                $"Accounts {string.Join(", ", invalid)} do not exist or do not hold {Roles.Committee}.")]);
        }

        // Diff instead of delete-and-add: the key (call_id, user_id) cannot be removed and re-added in one save.
        var existing = await db.CallCommittees.Where(m => m.CallId == callId).ToListAsync(ct);
        db.CallCommittees.RemoveRange(existing.Where(m => !committeeIds.Contains(m.UserId)));
        var present = existing.Select(m => m.UserId).ToHashSet();
        db.CallCommittees.AddRange(committeeIds.Where(id => !present.Contains(id)).Select(id => new CallCommittee { CallId = callId, UserId = id }));
        await db.SaveChangesAsync(ct);

        return await LoadDetailAsync(callId, ct);
    }

    public async Task<CallDetailResponse> PublishAsync(int callId, CancellationToken ct)
    {
        var call = await FindAsync(callId, ct);
        if (call.Status != CallStatus.Draft)
        {
            throw new StateTransitionException($"Call {callId} is {EnumText.ToApi(call.Status)}; only a DRAFT call can be published.");
        }

        EnsureDateRange(call.OpenDate, call.CloseDate);
        var weightTotal = await db.Criteria.Where(c => c.CallId == callId).SumAsync(c => (decimal?)c.WeightPercent, ct) ?? 0m;
        if (weightTotal != 100m)
        {
            throw new BusinessRuleException(ErrorCodes.CriterionWeightSum,
                $"The criteria weights of call {callId} sum to {weightTotal:0.##}%; they must sum to exactly 100% before publishing.");
        }

        Transition(call, CallStatus.Published);
        await db.SaveChangesAsync(ct);

        return await LoadDetailAsync(callId, ct);
    }

    public async Task<CallDetailResponse> CloseAsync(int callId, CancellationToken ct)
    {
        var call = await FindAsync(callId, ct);
        if (call.Status != CallStatus.Published)
        {
            throw new StateTransitionException($"Call {callId} is {EnumText.ToApi(call.Status)}; only a PUBLISHED call can be closed.");
        }

        Transition(call, CallStatus.Closed);
        await db.SaveChangesAsync(ct);

        return await LoadDetailAsync(callId, ct);
    }

    private sealed record CallRow(
        int CallId, string Code, string Title, int FiscalYear, DateOnly OpenDate, DateOnly CloseDate,
        decimal MaxBudget, CallStatus Status, DateTime CreatedAt);

    /// <summary>SRS 4.4: RO and Admin see every call; Researcher/PI see PUBLISHED and CLOSED; Committee sees its own calls.</summary>
    private IQueryable<Call> VisibleCalls()
    {
        var calls = db.Calls.AsNoTracking();
        if (user.IsInRole(Roles.ResearchOffice) || user.IsInRole(Roles.Admin))
        {
            return calls;
        }

        var seesPublished = user.IsInRole(Roles.Researcher) || user.IsInRole(Roles.PrincipalInvestigator);
        var seesOwn = user.IsInRole(Roles.Committee);
        var userId = user.UserId;

        return (seesPublished, seesOwn) switch
        {
            (true, true) => calls.Where(c => c.Status != CallStatus.Draft || c.Committee.Any(m => m.UserId == userId)),
            (true, false) => calls.Where(c => c.Status != CallStatus.Draft),
            (false, true) => calls.Where(c => c.Committee.Any(m => m.UserId == userId)),
            _ => calls.Where(_ => false),
        };
    }

    private async Task<Call> FindAsync(int callId, CancellationToken ct) =>
        await db.Calls.SingleOrDefaultAsync(c => c.CallId == callId, ct) ?? throw new NotFoundException("Call", callId);

    private static void EnsureDraft(Call call, string action)
    {
        if (call.Status != CallStatus.Draft)
        {
            throw new StateTransitionException($"Call {call.CallId} is {EnumText.ToApi(call.Status)}; only a DRAFT call can be {action}.");
        }
    }

    private static void EnsureDateRange(CallRequest request) => EnsureDateRange(request.OpenDate, request.CloseDate);

    private static void EnsureDateRange(DateOnly open, DateOnly close)
    {
        if (open >= close)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidDateRange, "open_date must be earlier than close_date.");
        }
    }

    private async Task EnsureCodeFreeAsync(string code, int? exceptCallId, CancellationToken ct)
    {
        if (await db.Calls.AnyAsync(c => c.Code == code && c.CallId != exceptCallId, ct))
        {
            throw new ValidationException([new ValidationFailure("Code", $"A call with code '{code}' already exists.")]);
        }
    }

    private void Transition(Call call, CallStatus to)
    {
        history.Record(WorkflowEntityType.Call, call.CallId, call.Status, to);
        call.Status = to;
    }

    private async Task<CallDetailResponse> LoadDetailAsync(int callId, CancellationToken ct)
    {
        var call = await db.Calls.AsNoTracking().SingleAsync(c => c.CallId == callId, ct);
        var criteria = await db.Criteria.AsNoTracking()
            .Where(c => c.CallId == callId)
            .OrderBy(c => c.CriterionId)
            .Select(c => new CriterionResponse(c.CriterionId, c.Name, c.Description, c.WeightPercent, c.MaxScore))
            .ToListAsync(ct);
        var committee = await (
                from m in db.CallCommittees.AsNoTracking()
                where m.CallId == callId
                join r in db.Researchers.AsNoTracking() on m.UserId equals r.UserId into researchers
                from r in researchers.DefaultIfEmpty()
                orderby m.UserId
                select new { m.UserId, r.FullName, r.Email })
            .ToListAsync(ct);

        return new CallDetailResponse(
            call.CallId, call.Code, call.Title, call.FiscalYear, call.OpenDate, call.CloseDate, call.MaxBudget,
            EnumText.ToApi(call.Status), call.CreatedAt,
            criteria.Sum(c => c.WeightPercent),
            criteria,
            committee.Select(m => new CommitteeMemberResponse(m.UserId, m.FullName, m.Email)).ToList());
    }
}
