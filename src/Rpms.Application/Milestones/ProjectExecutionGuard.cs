using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Domain;
using Rpms.Domain.Enums;

namespace Rpms.Application.Milestones;

/// <summary>Checks shared by the project execution modules (milestones, budgets).</summary>
internal static class ProjectExecutionGuard
{
    /// <summary>
    /// 404 for an unknown project, then the read scope of SRS 4.4: RO and Admin all, Researcher and PI own,
    /// Committee own calls.
    /// </summary>
    public static async Task EnsureCanViewProjectAsync(
        this IRpmsDbContext db, IRecordAccessService access, ICurrentUser user, int projectId, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct))
        {
            throw new NotFoundException("Project", projectId);
        }

        if (user.IsInRole(Roles.ResearchOffice) || user.IsInRole(Roles.Admin))
        {
            return;
        }

        var own = user.IsInRole(Roles.Researcher) || user.IsInRole(Roles.PrincipalInvestigator);
        if ((own && await access.IsProjectMemberAsync(projectId, ct))
            || (user.IsInRole(Roles.Committee) && await access.IsProjectCommitteeAsync(projectId, ct)))
        {
            return;
        }

        throw new ForbiddenException($"Project {projectId} is outside your scope.");
    }

    /// <summary>BR-10 (3): milestones and budgets change only while the project is ACTIVE (409).</summary>
    public static async Task EnsureProjectActiveAsync(this IRpmsDbContext db, int projectId, CancellationToken ct)
    {
        var status = await db.Projects.Where(p => p.ProjectId == projectId).Select(p => p.Status).SingleAsync(ct);
        if (status != ProjectStatus.Active)
        {
            throw new StateTransitionException(
                $"Project {projectId} is {EnumText.ToApi(status)}; it can be changed only while ACTIVE.");
        }
    }
}
