using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Application.Users;
using Rpms.Contracts.Common;
using Rpms.Contracts.Users;
using Rpms.Domain;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Infrastructure.Identity;

/// <summary>
/// Account administration (SRS 7.2, SCR-01). Locking is Identity's lockout with an end date of "never";
/// unlocking clears it and the failed-attempt counter. Only the Admin reaches it (Policies.ManageUsers).
/// </summary>
public sealed class UserService(
    UserManager<AppUser> userManager,
    RpmsDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock) : IUserService
{
    public async Task<PagedResult<UserResponse>> ListAsync(UserListQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();

        var users = Rows();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            users = users.Where(x => x.Email!.Contains(term) || (x.FullName != null && x.FullName.Contains(term)));
        }

        if (query.Role is not null)
        {
            users = users.Where(x => db.UserRoles.Any(ur => ur.UserId == x.Id
                && db.Roles.Any(role => role.Id == ur.RoleId && role.Name == query.Role)));
        }

        if (query.IsLocked is { } locked)
        {
            users = locked
                ? users.Where(x => x.LockoutEnd != null && x.LockoutEnd > now)
                : users.Where(x => x.LockoutEnd == null || x.LockoutEnd <= now);
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("fullname", false) => users.OrderBy(x => x.FullName).ThenBy(x => x.Id),
            ("fullname", true) => users.OrderByDescending(x => x.FullName).ThenBy(x => x.Id),
            (_, true) => users.OrderByDescending(x => x.Email).ThenBy(x => x.Id),
            _ => users.OrderBy(x => x.Email).ThenBy(x => x.Id),
        };

        var page = await ordered.ToPagedResultAsync(query, ct);

        var items = await ToResponsesAsync(page.Items, now, ct);
        return PagedResult<UserResponse>.Create(items, page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<UserResponse> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw Invalid("Email", "An account with this email already exists.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, LockoutEnabled = true };
        var created = await userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            throw Invalid(created.Errors.Any(e => e.Code.StartsWith("Password", StringComparison.Ordinal)) ? "Password" : "Email",
                string.Join(' ', created.Errors.Select(e => e.Description)));
        }

        var rolesAdded = await userManager.AddToRolesAsync(user, request.Roles);
        if (!rolesAdded.Succeeded)
        {
            throw new InvalidOperationException("Roles could not be assigned: " + string.Join(' ', rolesAdded.Errors.Select(e => e.Code)));
        }

        await transaction.CommitAsync(ct);
        return await GetAsync(user.Id, ct);
    }

    public async Task<UserResponse> UpdateRolesAsync(int userId, UpdateUserRolesRequest request, CancellationToken ct)
    {
        var user = await FindAsync(userId);
        if (userId == currentUser.UserId && !request.Roles.Contains(Roles.Admin))
        {
            throw new ForbiddenException("You cannot remove ROLE_ADM from your own account.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var current = await userManager.GetRolesAsync(user);
        var removed = await userManager.RemoveFromRolesAsync(user, current.Except(request.Roles).ToList());
        var added = await userManager.AddToRolesAsync(user, request.Roles.Except(current).ToList());
        if (!removed.Succeeded || !added.Succeeded)
        {
            throw new InvalidOperationException("Roles could not be updated.");
        }

        await transaction.CommitAsync(ct);
        return await GetAsync(userId, ct);
    }

    public async Task<UserResponse> SetLockAsync(int userId, LockUserRequest request, CancellationToken ct)
    {
        var user = await FindAsync(userId);
        if (request.Locked && userId == currentUser.UserId)
        {
            throw new ForbiddenException("You cannot lock your own account.");
        }

        if (request.Locked)
        {
            await userManager.SetLockoutEnabledAsync(user, true);
            await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        }
        else
        {
            await userManager.SetLockoutEndDateAsync(user, null);
            await userManager.ResetAccessFailedCountAsync(user);
        }

        return await GetAsync(userId, ct);
    }

    private async Task<AppUser> FindAsync(int userId) =>
        await userManager.FindByIdAsync(userId.ToString(System.Globalization.CultureInfo.InvariantCulture))
        ?? throw new NotFoundException("User", userId);

    private async Task<UserResponse> GetAsync(int userId, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var row = await Rows().Where(x => x.Id == userId).SingleAsync(ct);
        return (await ToResponsesAsync([row], clock.GetUtcNow(), ct)).Single();
    }

    private sealed class UserRow
    {
        public int Id { get; init; }
        public string? Email { get; init; }
        public DateTimeOffset? LockoutEnd { get; init; }
        public int? ResearcherId { get; init; }
        public string? FullName { get; init; }
        public int? OrgId { get; init; }
    }

    /// <summary>Accounts left-joined to their researcher profile (if any).</summary>
    private IQueryable<UserRow> Rows() =>
        from u in db.Users.AsNoTracking()
        join r in db.Researchers.AsNoTracking() on u.Id equals r.UserId into researchers
        from r in researchers.DefaultIfEmpty()
        select new UserRow
        {
            Id = u.Id,
            Email = u.Email,
            LockoutEnd = u.LockoutEnd,
            ResearcherId = (int?)r.ResearcherId,
            FullName = r.FullName,
            OrgId = (int?)r.OrgId,
        };

    private async Task<List<UserResponse>> ToResponsesAsync(IReadOnlyList<UserRow> rows, DateTimeOffset now, CancellationToken ct)
    {
        var ids = rows.Select(x => x.Id).ToList();
        var rolesByUser = (await (
                from ur in db.UserRoles
                join role in db.Roles on ur.RoleId equals role.Id
                where ids.Contains(ur.UserId)
                select new { ur.UserId, role.Name })
            .ToListAsync(ct))
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.Name!).Order().ToList());

        return rows.Select(x => new UserResponse(
            x.Id,
            x.Email ?? string.Empty,
            x.FullName,
            x.ResearcherId,
            x.OrgId,
            rolesByUser.GetValueOrDefault(x.Id, []),
            x.LockoutEnd > now)).ToList();
    }

    private static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);
}
