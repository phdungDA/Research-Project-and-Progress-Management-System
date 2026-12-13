using Rpms.Wpf.Decisions;

namespace Rpms.Wpf.Tests;

/// <summary>SCR-05 offers the 1st of next month as the project start date of an approval (SRS 2.3).</summary>
public sealed class DecisionStartDateTests
{
    private static DecisionEditorViewModel Editor(DateTime today) =>
        new(new FakeApi((_, _) => throw new InvalidOperationException("No request expected.")).Client,
            12, _ => true, () => Task.CompletedTask, () => today);

    [Theory]
    [InlineData("2026-12-14", "2027-01-01")]
    [InlineData("2026-01-31", "2026-02-01")]
    [InlineData("2026-03-01", "2026-04-01")]
    public void Approving_fills_in_the_first_of_next_month(string today, string expected)
    {
        var editor = Editor(DateTime.Parse(today));

        editor.Outcome = editor.Outcomes.Single(o => o.Value == "APPROVED");

        Assert.Equal(DateTime.Parse(expected), editor.StartDate);
    }

    [Fact]
    public void A_date_already_chosen_is_kept()
    {
        var editor = Editor(new DateTime(2026, 12, 14));
        editor.StartDate = new DateTime(2027, 3, 1);

        editor.Outcome = editor.Outcomes.Single(o => o.Value == "APPROVED");

        Assert.Equal(new DateTime(2027, 3, 1), editor.StartDate);
    }

    [Theory]
    [InlineData("REJECTED")]
    [InlineData("REVISION_REQUIRED")]
    public void Other_outcomes_leave_the_date_empty(string outcome)
    {
        var editor = Editor(new DateTime(2026, 12, 14));

        editor.Outcome = editor.Outcomes.Single(o => o.Value == outcome);

        Assert.Null(editor.StartDate);
    }
}
