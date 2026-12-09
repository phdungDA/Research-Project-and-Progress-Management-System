using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Domain.Enums;
using Rpms.Domain.History;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Infrastructure.Identity;

/// <inheritdoc />
public sealed class StatusHistoryService(IRpmsDbContext db, ICurrentUser user, TimeProvider clock) : IStatusHistoryService
{
    public void Record<TStatus>(WorkflowEntityType entityType, int entityId, TStatus? from, TStatus to, string? note = null)
        where TStatus : struct, Enum
    {
        db.WorkflowStatusHistory.Add(new WorkflowStatusHistory
        {
            EntityType = entityType,
            EntityId = entityId,
            FromStatus = from is null ? null : SnakeCase.ToUpper(from.Value.ToString()),
            ToStatus = SnakeCase.ToUpper(to.ToString()),
            ChangedBy = user.UserId,
            ChangedAt = clock.GetUtcNow().UtcDateTime,
            Note = note,
        });
    }
}
