using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Contracts.Proposals;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Proposals;

namespace Rpms.Application.Proposals;

/// <summary>XML import and export (SRS 7.3).</summary>
public sealed partial class ProposalService
{
    public async Task<ProposalDetailResponse> ImportXmlAsync(Stream xml, CancellationToken ct)
    {
        var data = proposalXml.Read(xml); // 400 with every XSD error; the database is not touched

        if (data.Milestones.Any(m => m.TargetMonth > data.Duration))
        {
            throw new BusinessRuleException(ErrorCodes.InvalidDateRange, "Every milestone TargetMonth must not exceed Duration.");
        }

        var content = await ValidateContentAsync(data, ct);

        var call = await db.Calls.AsNoTracking().SingleOrDefaultAsync(c => c.Code == data.CallCode, ct)
            ?? throw new NotFoundException("Call", data.CallCode);
        if (call.Status != CallStatus.Published)
        {
            throw new StateTransitionException(
                $"Call {call.Code} is {EnumText.ToApi(call.Status)}; proposals can only be imported into a PUBLISHED call.");
        }

        EnsureWithinCallWindow(call);

        if (data.Items.Sum(i => i.Amount) != data.TotalAmount || data.TotalAmount > call.MaxBudget)
        {
            throw new BusinessRuleException(ErrorCodes.BudgetExceeded,
                $"TotalAmount must equal the sum of the items and not exceed the call maximum {call.MaxBudget:0.##}.");
        }

        var investigators = data.CoInvestigators.Prepend(data.PrincipalInvestigator).ToList();
        var emails = investigators.Select(i => i.Email).ToList();
        var researchers = await db.Researchers.AsNoTracking().Where(r => emails.Contains(r.Email)).ToListAsync(ct);
        var byEmail = researchers.ToDictionary(r => r.Email, StringComparer.OrdinalIgnoreCase);
        var unknown = emails.Where(e => !byEmail.ContainsKey(e)).ToList();
        if (unknown.Count > 0)
        {
            throw new BusinessRuleException(ErrorCodes.XmlUnknownResearcher,
                $"No researcher has the email {string.Join(", ", unknown)}.");
        }

        var pi = byEmail[data.PrincipalInvestigator.Email];
        if (!user.IsInRole(Roles.ResearchOffice) && pi.UserId != user.UserId)
        {
            throw new ForbiddenException("Only the PI named in the file or the Research Office may import it.", ErrorCodes.NotProjectPi);
        }

        await EnsureHoldsPiRoleAsync(pi, ct);

        var organisationCodes = investigators.Select(i => i.OrganisationCode).Distinct().ToList();
        var knownCodes = await db.Organisations.Where(o => organisationCodes.Contains(o.Code)).Select(o => o.Code).ToListAsync(ct);
        var missing = organisationCodes.Except(knownCodes, StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0)
        {
            throw Invalid("OrganisationCode", $"Unknown organisation code {string.Join(", ", missing)}.");
        }

        var proposal = NewDraft(call.CallId, pi.OrgId, content);
        proposal.Members = investigators
            .Select(i => byEmail[i.Email].ResearcherId)
            .Select(id => new ProposalMember { ResearcherId = id, IsPi = id == pi.ResearcherId })
            .ToList();

        await SaveNewAsync(proposal, "Imported from XML", ct);
        return await LoadDetailAsync(proposal.ProposalId, ct);
    }

    public async Task<ProposalXmlFile> ExportXmlAsync(int proposalId, CancellationToken ct)
    {
        var proposal = await db.Proposals.AsNoTracking().Include(p => p.Call).SingleOrDefaultAsync(p => p.ProposalId == proposalId, ct)
            ?? throw new NotFoundException("Proposal", proposalId);
        if (!user.IsInRole(Roles.ResearchOffice)) // SRS 4.4: Researcher and PI export their own proposals only
        {
            await access.EnsureProposalMemberAsync(proposalId, ct);
        }

        var detail = await LoadDetailAsync(proposalId, ct);
        var pi = detail.Members.Single(m => m.IsPi);
        var data = new ProposalXmlData(
            proposal.Call!.Code,
            detail.Title,
            detail.ResearchField,
            new ProposalXmlInvestigator(pi.FullName, pi.Email, pi.OrgCode),
            detail.Members.Where(m => !m.IsPi).Select(m => new ProposalXmlInvestigator(m.FullName, m.Email, m.OrgCode)).ToList(),
            detail.DurationMonths,
            "VND",
            detail.RequestedBudget,
            detail.BudgetItems.Select(i => new ProposalXmlItem(i.Category, i.Amount)).ToList(),
            detail.Keywords,
            detail.Milestones.Select(m => new ProposalXmlMilestone(m.Code, m.Title, m.TargetMonth)).ToList());

        return new ProposalXmlFile($"proposal-{proposalId}.xml", proposalXml.Write(data));
    }

    /// <summary>What the XSD cannot express but the API also requires (case-insensitive duplicates, trimmed lengths…) → 400.</summary>
    private async Task<CreateProposalRequest> ValidateContentAsync(ProposalXmlData data, CancellationToken ct)
    {
        if (data.Currency != "VND")
        {
            throw Invalid("Currency", "Only VND budgets are supported.");
        }

        var emails = data.CoInvestigators.Prepend(data.PrincipalInvestigator).Select(i => i.Email).ToList();
        if (emails.Distinct(StringComparer.OrdinalIgnoreCase).Count() != emails.Count)
        {
            throw Invalid("Investigators", "An investigator is listed twice.");
        }

        var content = new CreateProposalRequest(
            CallId: 1, // resolved from callCode afterwards
            data.Title,
            data.Field,
            data.Duration,
            data.Items.Select(i => new ProposalBudgetItemDto(i.Category, i.Amount)).ToList(),
            data.Keywords,
            data.Milestones.Select(m => new ProposalMilestoneDto(m.Code, m.Title, m.TargetMonth)).ToList());
        await new CreateProposalRequestValidator().ValidateAndThrowAsync(content, ct);
        return content;
    }
}
