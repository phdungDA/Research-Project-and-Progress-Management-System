using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.EntityFrameworkCore.Metadata;
using Rpms.Application.Common;
using Rpms.Domain.Budgets;
using Rpms.Domain.Calls;
using Rpms.Domain.Decisions;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Expenses;
using Rpms.Domain.History;
using Rpms.Domain.Milestones;
using Rpms.Domain.Organisations;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;
using Rpms.Domain.Researchers;
using Rpms.Domain.Reviews;
using Rpms.Infrastructure.Identity;

namespace Rpms.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context: 13 core entities + 9 support tables (SRS 5.1, 5.2) + ASP.NET Core Identity.
/// Shared file: change only through a PR reviewed by A; only A adds migrations (AGENTS.md sections 4, 5).
/// </summary>
public class RpmsDbContext(DbContextOptions<RpmsDbContext> options)
    : IdentityDbContext<AppUser, AppRole, int>(options), IRpmsDbContext
{
    public DbSet<Organisation> Organisations => Set<Organisation>();
    public DbSet<Researcher> Researchers => Set<Researcher>();
    public DbSet<Reviewer> Reviewers => Set<Reviewer>();
    public DbSet<Call> Calls => Set<Call>();
    public DbSet<Criterion> Criteria => Set<Criterion>();
    public DbSet<CallCommittee> CallCommittees => Set<CallCommittee>();
    public DbSet<Proposal> Proposals => Set<Proposal>();
    public DbSet<ProposalMember> ProposalMembers => Set<ProposalMember>();
    public DbSet<ProposalKeyword> ProposalKeywords => Set<ProposalKeyword>();
    public DbSet<ProposalMilestone> ProposalMilestones => Set<ProposalMilestone>();
    public DbSet<ProposalBudgetItem> ProposalBudgetItems => Set<ProposalBudgetItem>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<ReviewScore> ReviewScores => Set<ReviewScore>();
    public DbSet<CoiDeclaration> CoiDeclarations => Set<CoiDeclaration>();
    public DbSet<Decision> Decisions => Set<Decision>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<FinalEvaluation> FinalEvaluations => Set<FinalEvaluation>();
    public DbSet<Milestone> Milestones => Set<Milestone>();
    public DbSet<Deliverable> Deliverables => Set<Deliverable>();
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<WorkflowStatusHistory> WorkflowStatusHistory => Set<WorkflowStatusHistory>();

    /// <summary>
    /// Relationships that delete their children with the parent. They match the only hard deletes
    /// allowed by BR-10: a DRAFT Call (criteria, committee), a DRAFT Proposal (members, keywords,
    /// planned milestones, budget items). Review → Review_Score is a composition. Every other
    /// foreign key is RESTRICT, which also avoids multiple cascade paths in SQL Server.
    /// </summary>
    private static readonly HashSet<(Type Dependent, Type Principal)> CascadeDeletes =
    [
        (typeof(Criterion), typeof(Call)),
        (typeof(CallCommittee), typeof(Call)),
        (typeof(ProposalMember), typeof(Proposal)),
        (typeof(ProposalKeyword), typeof(Proposal)),
        (typeof(ProposalMilestone), typeof(Proposal)),
        (typeof(ProposalBudgetItem), typeof(Proposal)),
        (typeof(ReviewScore), typeof(Review)),
    ];

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(RpmsDbContext).Assembly);
        ApplyRpmsConventions(builder);
    }

    /// <summary>Timestamps are stored as UTC; DATETIME2 drops the kind, so restore it for the "Z" suffix (SRS 7.1).</summary>
    private static readonly ValueConverter<DateTime, DateTime> UtcDateTimeConverter =
        new(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>
    /// Conventions for the business tables (not the Identity tables):
    /// snake_case columns, enums as upper snake case strings, money as DECIMAL(18,2), RESTRICT deletes.
    /// </summary>
    private static void ApplyRpmsConventions(ModelBuilder builder)
    {
        var domainTypes = builder.Model.GetEntityTypes()
            .Where(t => t.ClrType.Namespace?.StartsWith("Rpms.Domain", StringComparison.Ordinal) == true)
            .ToList();

        foreach (var entityType in domainTypes)
        {
            foreach (var property in entityType.GetProperties())
            {
                property.SetColumnName(SnakeCase.ToLower(property.Name));

                var clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (clrType.IsEnum)
                {
                    var converterType = typeof(UpperSnakeEnumConverter<>).MakeGenericType(clrType);
                    property.SetValueConverter((Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter)Activator.CreateInstance(converterType)!);
                    property.SetMaxLength(30);
                    property.SetIsUnicode(false);
                }
                else if (clrType == typeof(DateTime))
                {
                    property.SetValueConverter(UtcDateTimeConverter);
                }
                else if (clrType == typeof(decimal) && property.GetPrecision() is null)
                {
                    property.SetPrecision(18);
                    property.SetScale(2);
                }
            }

            foreach (var foreignKey in entityType.GetForeignKeys())
            {
                var pair = (entityType.ClrType, foreignKey.PrincipalEntityType.ClrType);
                foreignKey.DeleteBehavior = CascadeDeletes.Contains(pair) ? DeleteBehavior.Cascade : DeleteBehavior.Restrict;
            }
        }
    }
}
