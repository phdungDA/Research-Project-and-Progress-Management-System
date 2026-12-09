using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Rpms.Domain.Enums;
using Rpms.Domain.Proposals;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Tests.Persistence;

/// <summary>Checks that the EF model matches SRS 5.1/5.2 without opening a database connection.</summary>
public class RpmsDbContextModelTests
{
    private static readonly IModel Model = CreateContext().Model;

    private static RpmsDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<RpmsDbContext>()
            .UseSqlServer(@"Server=(localdb)\MSSQLLocalDB;Database=ModelOnly;Trusted_Connection=True")
            .Options);

    private static IEnumerable<IEntityType> DomainTypes =>
        Model.GetEntityTypes().Where(t => t.ClrType.Namespace!.StartsWith("Rpms.Domain", StringComparison.Ordinal));

    [Fact]
    public void Model_has_the_22_srs_tables()
    {
        string[] expected =
        [
            "Call", "Proposal", "Researcher", "Organisation", "Reviewer", "Criterion", "Review", "Decision",
            "Project", "Milestone", "Deliverable", "Budget", "Expense",
            "Proposal_Member", "Proposal_Keyword", "Proposal_Milestone", "Proposal_Budget_Item", "Review_Score",
            "COI_Declaration", "Call_Committee", "Final_Evaluation", "Workflow_Status_History",
        ];

        var tables = DomainTypes.Select(t => t.GetTableName()).ToList();

        Assert.Equal(expected.Order(), tables.Order());
    }

    [Fact]
    public void Business_columns_are_snake_case()
    {
        var reviewType = Model.FindEntityType(typeof(Rpms.Domain.Reviews.Review))!;
        var column = reviewType.FindProperty(nameof(Rpms.Domain.Reviews.Review.CoiConfirmedAt))!.GetColumnName();

        Assert.Equal("coi_confirmed_at", column);
        Assert.All(DomainTypes.SelectMany(t => t.GetProperties()), p => Assert.Matches("^[a-z0-9_]+$", p.GetColumnName()));
    }

    [Fact]
    public void Proposal_member_allows_at_most_one_pi()
    {
        var index = Model.FindEntityType(typeof(ProposalMember))!.GetIndexes()
            .Single(i => i.GetDatabaseName() == "UX_Proposal_Member_SinglePi");

        Assert.True(index.IsUnique);
        Assert.Equal("[is_pi] = 1", index.GetFilter());
    }

    [Fact]
    public void Proposal_and_expense_have_rowversion()
    {
        Assert.True(Model.FindEntityType(typeof(Proposal))!.FindProperty(nameof(Proposal.RowVersion))!.IsConcurrencyToken);
        Assert.True(Model.FindEntityType(typeof(Rpms.Domain.Expenses.Expense))!.FindProperty("RowVersion")!.IsConcurrencyToken);
    }

    [Fact]
    public void Money_is_decimal_18_2_and_scores_are_decimal_5_2()
    {
        var budget = Model.FindEntityType(typeof(Proposal))!.FindProperty(nameof(Proposal.RequestedBudget))!;
        var score = Model.FindEntityType(typeof(Rpms.Domain.Reviews.ReviewScore))!.FindProperty("Score")!;

        Assert.Equal((18, 2), (budget.GetPrecision(), budget.GetScale()));
        Assert.Equal((5, 2), (score.GetPrecision(), score.GetScale()));
    }

    [Fact]
    public void Only_draft_children_cascade_on_delete()
    {
        var cascading = DomainTypes
            .SelectMany(t => t.GetForeignKeys())
            .Where(fk => fk.DeleteBehavior == DeleteBehavior.Cascade)
            .Select(fk => $"{fk.PrincipalEntityType.ClrType.Name}->{fk.DeclaringEntityType.ClrType.Name}")
            .Order()
            .ToList();

        string[] expected =
        [
            "Call->CallCommittee", "Call->Criterion", "Proposal->ProposalBudgetItem", "Proposal->ProposalKeyword",
            "Proposal->ProposalMember", "Proposal->ProposalMilestone", "Review->ReviewScore",
        ];
        Assert.Equal(expected, cascading);
    }

    [Theory]
    [InlineData(ProposalStatus.UnderReview, "UNDER_REVIEW")]
    [InlineData(ProposalStatus.RevisionRequired, "REVISION_REQUIRED")]
    [InlineData(ProposalStatus.Draft, "DRAFT")]
    public void Proposal_status_is_stored_with_the_srs_name(ProposalStatus status, string stored)
    {
        var converter = Model.FindEntityType(typeof(Proposal))!.FindProperty(nameof(Proposal.Status))!.GetValueConverter()!;

        Assert.Equal(stored, converter.ConvertToProvider(status));
        Assert.Equal(status, converter.ConvertFromProvider(stored));
    }

    [Theory]
    [InlineData(ExpenseStatus.PendingPi, "PENDING_PI")]
    [InlineData(ExpenseStatus.PendingRo, "PENDING_RO")]
    public void Expense_status_is_stored_with_the_srs_name(ExpenseStatus status, string stored)
    {
        Assert.Equal(stored, UpperSnakeEnumConverter<ExpenseStatus>.ToProvider(status));
        Assert.Equal(status, UpperSnakeEnumConverter<ExpenseStatus>.FromProvider(stored));
    }
}
