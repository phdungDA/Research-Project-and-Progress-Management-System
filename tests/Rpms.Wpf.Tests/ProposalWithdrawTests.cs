using Rpms.Contracts.Proposals;
using Rpms.Wpf.Proposals;

namespace Rpms.Wpf.Tests;

/// <summary>SCR-03 offers Withdraw to the PI while the proposal is DRAFT, SUBMITTED or REVISION_REQUIRED (SRS 2.2).</summary>
public sealed class ProposalWithdrawTests
{
    private static ProposalDetailResponse Proposal(string status) => new(5, 1, "CALL-1", "Call", 1, "FIT",
        "Title of the proposal", "AI", 12, 100_000_000m, status, 1, null, DateTime.UtcNow, DateTime.UtcNow, [1],
        [new ProposalMemberResponse(1, "PI", "pi@example.com", "FIT", true)], ["a", "b", "c"],
        [new ProposalMilestoneDto("M1", "Design", 3)], []);

    private static ProposalEditorViewModel Editor(string status, params string[] roles) =>
        new(new FakeApi((_, _) => FakeApi.Ok(Proposal(status))).Client, FakeApi.User(roles), Proposal(status), [],
            _ => true, _ => Task.CompletedTask, _ => null);

    [Theory]
    [InlineData("DRAFT", true)]
    [InlineData("SUBMITTED", true)]
    [InlineData("REVISION_REQUIRED", true)]
    [InlineData("UNDER_REVIEW", false)]
    [InlineData("APPROVED", false)]
    [InlineData("REJECTED", false)]
    [InlineData("CANCELLED", false)]
    public void The_pi_may_withdraw_until_peer_review_starts_or_when_revision_is_required(string status, bool expected)
    {
        Assert.Equal(expected, Editor(status, "ROLE_PI").CanWithdraw);
    }

    [Fact]
    public void Only_the_pi_of_the_proposal_sees_withdraw()
    {
        Assert.False(Editor("REVISION_REQUIRED", "ROLE_RES").CanWithdraw);
        Assert.False(Editor("REVISION_REQUIRED", "ROLE_RO").CanWithdraw);
    }
}
