using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Infrastructure.Identity;

public sealed class UserDirectory(RpmsDbContext db) : IUserDirectory
{
    public async Task<IReadOnlySet<int>> GetUserIdsInRoleAsync(IReadOnlyCollection<int> userIds, string role, CancellationToken ct)
    {
        var ids = await (
                from ur in db.UserRoles
                join r in db.Roles on ur.RoleId equals r.Id
                where r.Name == role && userIds.Contains(ur.UserId)
                select ur.UserId)
            .ToListAsync(ct);
        return ids.ToHashSet();
    }

    public IQueryable<int> UserIdsInRole(string role) =>
        from ur in db.UserRoles
        join r in db.Roles on ur.RoleId equals r.Id
        where r.Name == role
        select ur.UserId;

    public async Task<IReadOnlyDictionary<int, string>> GetEmailsAsync(IReadOnlyCollection<int> userIds, CancellationToken ct) =>
        await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Email!, ct);
}
