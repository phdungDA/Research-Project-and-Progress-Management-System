using Rpms.Domain.Enums;
using Rpms.Domain.Proposals;
using Rpms.Domain.Researchers;

namespace Rpms.Domain.Reviews;

/// <summary>Peer review (SRS 5.1 #07). Scores can be saved only after CoiConfirmedAt is set.</summary>
public class Review
{
    public int ReviewId { get; set; }
    public int ProposalId { get; set; }
    public int ReviewerId { get; set; }
    public int RoundNo { get; set; }
    public ReviewStatus Status { get; set; } = ReviewStatus.Assigned;
    public DateTime? CoiConfirmedAt { get; set; }
    public DeclineReason? DeclineReason { get; set; }
    public string? DeclineNote { get; set; }
    public decimal? TotalScore { get; set; }
    public Recommendation? Recommendation { get; set; }
    public string? Comments { get; set; }
    public DateTime AssignedAt { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateTime? SubmittedAt { get; set; }

    public Proposal? Proposal { get; set; }
    public Reviewer? Reviewer { get; set; }
    public List<ReviewScore> Scores { get; set; } = [];
}
