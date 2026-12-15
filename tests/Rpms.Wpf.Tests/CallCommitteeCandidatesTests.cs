using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.Researchers;
using Rpms.Wpf.Calls;

namespace Rpms.Wpf.Tests;

/// <summary>SCR-02 offers only researchers whose account holds ROLE_COM as committee members.</summary>
public sealed class CallCommitteeCandidatesTests
{
    private static CallDetailResponse Call() => new(7, "CALL-1", "Call", 2026,
        new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), 1_000m, "DRAFT", DateTime.UtcNow, 100m,
        [new CriterionResponse(1, "Quality", null, 100m, 10m)], []);

    private static ResearcherResponse Researcher(int id, int? userId, string name) =>
        new(id, userId, 1, "FIT", name, $"r{id}@rpms.test", null, null, null);

    private static PagedResult<ResearcherResponse> Page(params ResearcherResponse[] items) =>
        PagedResult<ResearcherResponse>.Create(items, 1, 100, items.Length);

    [Fact]
    public async Task The_search_asks_the_api_for_committee_accounts_only()
    {
        var api = new FakeApi((_, _) => FakeApi.Ok(Page(Researcher(1, 11, "Committee One"))));
        var editor = new CallEditorViewModel(api.Client, true, Call(), _ => true, _ => Task.CompletedTask)
        {
            CandidateSearch = " one ",
        };

        await editor.FindCandidatesCommand.ExecuteAsync(null);

        Assert.Equal(["GET researchers?pageSize=100&role=ROLE_COM&search=one"], api.Calls);
        Assert.Equal(11, Assert.Single(editor.Candidates).UserId);
        Assert.False(editor.IsError);
    }

    [Fact]
    public async Task No_committee_account_is_reported()
    {
        var api = new FakeApi((_, _) => FakeApi.Ok(Page()));
        var editor = new CallEditorViewModel(api.Client, true, Call(), _ => true, _ => Task.CompletedTask);

        await editor.FindCandidatesCommand.ExecuteAsync(null);

        Assert.Empty(editor.Candidates);
        Assert.True(editor.IsError);
        Assert.Contains("ROLE_COM", editor.Message);
    }
}
