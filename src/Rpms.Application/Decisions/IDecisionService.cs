using Rpms.Contracts.Decisions;

namespace Rpms.Application.Decisions;

/// <summary>Committee decisions (SRS 7.2 Decisions; BR-05, BR-08, BR-03 (2)(3)).</summary>
public interface IDecisionService
{
    Task<ProposalDecisionsResponse> GetAsync(int proposalId, CancellationToken ct);

    /// <summary>Issues the decision of the current round; APPROVED also creates the project.</summary>
    Task<DecisionResponse> CreateAsync(int proposalId, DecisionRequest request, CancellationToken ct);
}
