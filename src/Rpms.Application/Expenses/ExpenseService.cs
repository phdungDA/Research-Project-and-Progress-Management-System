using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Application.Milestones;
using Rpms.Contracts.Common;
using Rpms.Contracts.Expenses;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;

namespace Rpms.Application.Expenses;

/// <summary>
/// Expenses of a project (SRS 2.2, 4.4, 6.2 BR-03 (5), BR-04 (5), BR-10 (3)). Every write first locks the project
/// row, so approvals, budget edits and the closing or cancelling of one project run one after another; the
/// rowversion of the expense turns any other concurrent write into 409 ERR_CONCURRENCY_CONFLICT.
/// </summary>
public sealed class ExpenseService(
    IRpmsDbContext db,
    ICurrentUser user,
    IRecordAccessService access,
    IStatusHistoryService history,
    TimeProvider clock) : IExpenseService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public async Task<PagedResult<ExpenseResponse>> ListAsync(int projectId, ExpenseListQuery query, CancellationToken ct)
    {
        await db.EnsureCanViewProjectAsync(access, user, projectId, ct);
        var expenses = db.Expenses.AsNoTracking().Where(e => e.Budget!.ProjectId == projectId);

        if (EnumText.TryParse<ExpenseStatus>(query.Status, out var status))
        {
            expenses = expenses.Where(e => e.Status == status);
        }

        if (EnumText.TryParse<BudgetCategory>(query.Category, out var category))
        {
            expenses = expenses.Where(e => e.Budget!.Category == category);
        }

        if (query.From is { } from)
        {
            expenses = expenses.Where(e => e.ExpenseDate >= from);
        }

        if (query.To is { } to)
        {
            expenses = expenses.Where(e => e.ExpenseDate <= to);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            expenses = expenses.Where(e => e.Description.Contains(term)
                                           || (e.InvoiceRef != null && e.InvoiceRef.Contains(term)));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("amount", false) => expenses.OrderBy(e => e.Amount),
            ("amount", true) => expenses.OrderByDescending(e => e.Amount),
            ("status", false) => expenses.OrderBy(e => e.Status),
            ("status", true) => expenses.OrderByDescending(e => e.Status),
            ("category", false) => expenses.OrderBy(e => e.Budget!.Category),
            ("category", true) => expenses.OrderByDescending(e => e.Budget!.Category),
            ("description", false) => expenses.OrderBy(e => e.Description),
            ("description", true) => expenses.OrderByDescending(e => e.Description),
            (_, true) => expenses.OrderByDescending(e => e.ExpenseDate),
            _ => expenses.OrderBy(e => e.ExpenseDate),
        };

        var page = await Project(ordered.ThenBy(e => e.ExpenseId)).ToPagedResultAsync(query, ct);
        return PagedResult<ExpenseResponse>.Create(
            page.Items.Select(ToResponse).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<ExpenseResponse> CreateAsync(
        int projectId, CreateExpenseRequest request, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct))
        {
            throw new NotFoundException("Project", projectId);
        }

        await access.EnsureProjectMemberAsync(projectId, ct);

        await using var transaction = await LockActiveProjectAsync(projectId, ct);
        if (!await db.Budgets.AnyAsync(b => b.BudgetId == request.BudgetId && b.ProjectId == projectId, ct))
        {
            throw new ValidationException(
                [new ValidationFailure(nameof(request.BudgetId), "The budget line is not part of this project.")]);
        }

        await EnsureExpenseDateAsync(projectId, request.ExpenseDate, ct);

        var expense = new Expense
        {
            BudgetId = request.BudgetId,
            Description = request.Description.Trim(),
            Amount = request.Amount,
            ExpenseDate = request.ExpenseDate,
            InvoiceRef = string.IsNullOrWhiteSpace(request.InvoiceRef) ? null : request.InvoiceRef.Trim(),
            Status = await access.IsProjectPiAsync(projectId, ct) ? ExpenseStatus.PendingRo : ExpenseStatus.PendingPi,
            CreatedBy = user.UserId,
        };
        db.Expenses.Add(expense);
        await db.SaveChangesAsync(ct); // the history needs the id

        history.Record<ExpenseStatus>(WorkflowEntityType.Expense, expense.ExpenseId, null, expense.Status);
        await CommitAsync(transaction, ct);
        return await ReadAsync(expense.ExpenseId, ct);
    }

    public async Task<ExpenseResponse> ConfirmAsync(int expenseId, CancellationToken ct)
    {
        var projectId = await ProjectIdAsync(expenseId, ct);
        await access.EnsureProjectPiAsync(projectId, ct);

        await using var transaction = await LockActiveProjectAsync(projectId, ct);
        var expense = await LoadAsync(expenseId, ct);
        EnsureStatus(expense, ExpenseStatus.PendingPi, "confirmed");

        Move(expense, ExpenseStatus.PendingRo);
        expense.PiConfirmedAt = Now();
        await CommitAsync(transaction, ct);
        return await ReadAsync(expenseId, ct);
    }

    public async Task<ExpenseResponse> ApproveAsync(int expenseId, CancellationToken ct)
    {
        var projectId = await ProjectIdAsync(expenseId, ct);
        await EnsureNotProjectMemberAsync(projectId, ct);

        await using var transaction = await LockActiveProjectAsync(projectId, ct);
        var expense = await LoadAsync(expenseId, ct);
        EnsureStatus(expense, ExpenseStatus.PendingRo, "approved");
        await EnsureWithinBudgetLineAsync(expense, ct);

        Move(expense, ExpenseStatus.Approved);
        expense.ApprovedBy = user.UserId;
        expense.ApprovedAt = Now();
        await CommitAsync(transaction, ct);
        return await ReadAsync(expenseId, ct);
    }

    public async Task<ExpenseResponse> RejectAsync(
        int expenseId, RejectExpenseRequest request, CancellationToken ct)
    {
        var projectId = await ProjectIdAsync(expenseId, ct);
        var isPi = await access.IsProjectPiAsync(projectId, ct);
        if (!isPi && !user.IsInRole(Roles.ResearchOffice))
        {
            throw new ForbiddenException(
                $"Only the PI of project {projectId} or the Research Office may reject its expenses.",
                ErrorCodes.NotProjectPi);
        }

        // No ACTIVE check: BR-10 (3) locks creating, confirming and approving. Rejecting is what clears a claim
        // still pending on a project that has been evaluated or closed.
        await using var transaction = await LockProjectAsync(projectId, ct);
        var expense = await LoadAsync(expenseId, ct);
        switch (expense.Status)
        {
            case ExpenseStatus.PendingPi when !isPi:
                throw new ForbiddenException(
                    $"Only the PI of project {projectId} may reject an expense waiting for the PI.",
                    ErrorCodes.NotProjectPi);
            case ExpenseStatus.PendingRo when !user.IsInRole(Roles.ResearchOffice):
                throw new ForbiddenException("Only the Research Office may reject an expense waiting for it.");
            case ExpenseStatus.PendingRo:
                await EnsureNotProjectMemberAsync(projectId, ct);
                break;
            case ExpenseStatus.Approved or ExpenseStatus.Rejected:
                throw new StateTransitionException(
                    $"Expense {expenseId} is {EnumText.ToApi(expense.Status)} and cannot be rejected.");
        }

        var reason = request.Reason.Trim();
        Move(expense, ExpenseStatus.Rejected, reason);
        expense.RejectReason = reason;
        await CommitAsync(transaction, ct);
        return await ReadAsync(expenseId, ct);
    }

    public async Task RejectPendingExpensesAsync(int projectId, string reason, CancellationToken ct)
    {
        var pending = await db.Expenses
            .Where(e => e.Budget!.ProjectId == projectId
                        && (e.Status == ExpenseStatus.PendingPi || e.Status == ExpenseStatus.PendingRo))
            .ToListAsync(ct);
        foreach (var expense in pending)
        {
            Move(expense, ExpenseStatus.Rejected, reason);
            expense.RejectReason = reason;
        }
    }

    private async Task<int> ProjectIdAsync(int expenseId, CancellationToken ct) =>
        await db.Expenses.Where(e => e.ExpenseId == expenseId)
            .Select(e => (int?)e.Budget!.ProjectId)
            .SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException("Expense", expenseId);

    /// <summary>Tracked, and read after the project lock so the status is the current one.</summary>
    private Task<Expense> LoadAsync(int expenseId, CancellationToken ct) =>
        db.Expenses.SingleAsync(e => e.ExpenseId == expenseId, ct);

    /// <summary>
    /// Starts a transaction holding a write lock on the project row (the update changes nothing), the same lock
    /// that BudgetService and the project lifecycle take.
    /// </summary>
    private async Task<IDbContextTransaction> LockProjectAsync(int projectId, CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Projects.Where(p => p.ProjectId == projectId)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, p => p.Status), ct);
        return transaction;
    }

    /// <summary>BR-10 (3), checked under the lock.</summary>
    private async Task<IDbContextTransaction> LockActiveProjectAsync(int projectId, CancellationToken ct)
    {
        var transaction = await LockProjectAsync(projectId, ct);
        try
        {
            await db.EnsureProjectActiveAsync(projectId, ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync(); // rolls back and releases the lock
            throw;
        }
    }

    /// <summary>SRS 4.4: nobody approves or rejects, as Research Office, expenses of a project they belong to.</summary>
    private async Task EnsureNotProjectMemberAsync(int projectId, CancellationToken ct)
    {
        if (await access.IsProjectMemberAsync(projectId, ct))
        {
            throw new ForbiddenException($"You are a member of project {projectId} and cannot decide on its expenses.");
        }
    }

    /// <summary>BR-04 (5): within the project dates and not after today (Vietnam time).</summary>
    private async Task EnsureExpenseDateAsync(int projectId, DateOnly date, CancellationToken ct)
    {
        var project = await db.Projects.Where(p => p.ProjectId == projectId)
            .Select(p => new { p.StartDate, p.EndDate })
            .SingleAsync(ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(VietnamOffset).DateTime);
        if (date < project.StartDate || date > project.EndDate || date > today)
        {
            throw new BusinessRuleException(ErrorCodes.InvalidDateRange,
                $"The expense date must be between {project.StartDate:yyyy-MM-dd} and {project.EndDate:yyyy-MM-dd} "
                + $"and not after {today:yyyy-MM-dd}.");
        }
    }

    /// <summary>BR-03 (5): the APPROVED expenses of the line plus this one stay within its planned amount.</summary>
    private async Task EnsureWithinBudgetLineAsync(Expense expense, CancellationToken ct)
    {
        var planned = await db.Budgets.Where(b => b.BudgetId == expense.BudgetId)
            .Select(b => b.PlannedAmount)
            .SingleAsync(ct);
        var spent = await db.Expenses
            .Where(e => e.BudgetId == expense.BudgetId && e.Status == ExpenseStatus.Approved)
            .SumAsync(e => e.Amount, ct);
        if (spent + expense.Amount > planned)
        {
            throw new BusinessRuleException(ErrorCodes.BudgetExceeded,
                $"The budget line has {planned - spent:0.##} left, less than the {expense.Amount:0.##} of this expense.");
        }
    }

    private static void EnsureStatus(Expense expense, ExpenseStatus required, string action)
    {
        if (expense.Status != required)
        {
            throw new StateTransitionException(
                $"Expense {expense.ExpenseId} is {EnumText.ToApi(expense.Status)}; "
                + $"only a {EnumText.ToApi(required)} expense can be {action}.");
        }
    }

    private void Move(Expense expense, ExpenseStatus to, string? note = null)
    {
        history.Record<ExpenseStatus>(WorkflowEntityType.Expense, expense.ExpenseId, expense.Status, to, note);
        expense.Status = to;
    }

    private async Task CommitAsync(IDbContextTransaction transaction, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct); // a stale rowversion becomes 409 ERR_CONCURRENCY_CONFLICT in the API
        await transaction.CommitAsync(ct);
    }

    private async Task<ExpenseResponse> ReadAsync(int expenseId, CancellationToken ct) =>
        ToResponse(await Project(db.Expenses.AsNoTracking().Where(e => e.ExpenseId == expenseId)).SingleAsync(ct));

    private IQueryable<Row> Project(IQueryable<Expense> expenses) => expenses.Select(e => new Row(
        e,
        e.Budget!.ProjectId,
        e.Budget.Category,
        db.Researchers.Where(r => r.UserId == e.CreatedBy).Select(r => r.FullName).FirstOrDefault()));

    private static ExpenseResponse ToResponse(Row row) => new(
        row.Expense.ExpenseId, row.ProjectId, row.Expense.BudgetId, EnumText.ToApi(row.Category),
        row.Expense.Description, row.Expense.Amount, row.Expense.ExpenseDate, row.Expense.InvoiceRef,
        EnumText.ToApi(row.Expense.Status), row.Expense.CreatedBy, row.CreatedByName, row.Expense.PiConfirmedAt,
        row.Expense.ApprovedBy, row.Expense.ApprovedAt, row.Expense.RejectReason);

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;

    private sealed record Row(Expense Expense, int ProjectId, BudgetCategory Category, string? CreatedByName);
}
