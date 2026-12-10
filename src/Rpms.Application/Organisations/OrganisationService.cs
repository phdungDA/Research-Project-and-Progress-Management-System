using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Contracts.Common;
using Rpms.Contracts.Organisations;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;

namespace Rpms.Application.Organisations;

public sealed class OrganisationService(IRpmsDbContext db) : IOrganisationService
{
    public async Task<PagedResult<OrganisationResponse>> ListAsync(OrganisationListQuery query, CancellationToken ct)
    {
        var units = db.Organisations.AsNoTracking();

        if (EnumText.TryParse<OrgType>(query.OrgType, out var type))
        {
            units = units.Where(o => o.OrgType == type);
        }

        if (query.IsActive is { } active)
        {
            units = units.Where(o => o.IsActive == active);
        }

        if (query.ParentOrgId is { } parentId)
        {
            units = units.Where(o => o.ParentOrgId == parentId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            units = units.Where(o => o.Code.Contains(term) || o.Name.Contains(term));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("name", false) => units.OrderBy(o => o.Name).ThenBy(o => o.OrgId),
            ("name", true) => units.OrderByDescending(o => o.Name).ThenBy(o => o.OrgId),
            ("orgtype", false) => units.OrderBy(o => o.OrgType).ThenBy(o => o.OrgId),
            ("orgtype", true) => units.OrderByDescending(o => o.OrgType).ThenBy(o => o.OrgId),
            (_, true) => units.OrderByDescending(o => o.Code),
            _ => units.OrderBy(o => o.Code),
        };

        var page = await ordered.ToPagedResultAsync(query, ct);
        return PagedResult<OrganisationResponse>.Create(
            page.Items.Select(ToResponse).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<OrganisationResponse> CreateAsync(OrganisationRequest request, CancellationToken ct)
    {
        var unit = new Organisation();
        await ApplyAsync(unit, request, ct);
        db.Organisations.Add(unit);
        await db.SaveChangesAsync(ct);
        return ToResponse(unit);
    }

    public async Task<OrganisationResponse> UpdateAsync(int orgId, OrganisationRequest request, CancellationToken ct)
    {
        var unit = await db.Organisations.SingleOrDefaultAsync(o => o.OrgId == orgId, ct)
            ?? throw new NotFoundException("Organisation", orgId);
        await ApplyAsync(unit, request, ct);
        await db.SaveChangesAsync(ct);
        return ToResponse(unit);
    }

    private async Task ApplyAsync(Organisation unit, OrganisationRequest request, CancellationToken ct)
    {
        if (await db.Organisations.AnyAsync(o => o.Code == request.Code && o.OrgId != unit.OrgId, ct))
        {
            throw Invalid("Code", $"A unit with code '{request.Code}' already exists.");
        }

        if (request.ParentOrgId is { } parentId)
        {
            var parents = await db.Organisations.AsNoTracking().ToDictionaryAsync(o => o.OrgId, o => o.ParentOrgId, ct);
            if (!parents.ContainsKey(parentId))
            {
                throw Invalid("ParentOrgId", $"Unit {parentId} does not exist.");
            }

            // Walking up from the new parent must reach the root without meeting this unit or looping
            // (two edits at the same moment could have left a loop in the data).
            var visited = new HashSet<int>();
            for (int? id = parentId; id is not null; id = parents[id.Value])
            {
                if (id == unit.OrgId || !visited.Add(id.Value))
                {
                    throw Invalid("ParentOrgId", "A unit cannot be placed under itself, one of its own sub-units or a loop of units.");
                }
            }
        }

        unit.Code = request.Code;
        unit.Name = request.Name.Trim();
        unit.OrgType = EnumText.TryParse<OrgType>(request.OrgType, out var type) ? type : throw Invalid("OrgType", "Unknown type.");
        unit.ParentOrgId = request.ParentOrgId;
        unit.IsActive = request.IsActive;
    }

    private static OrganisationResponse ToResponse(Organisation o) =>
        new(o.OrgId, o.ParentOrgId, o.Code, o.Name, EnumText.ToApi(o.OrgType), o.IsActive);

    private static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);
}
