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
}
