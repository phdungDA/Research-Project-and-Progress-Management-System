using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rpms.Domain;
using Rpms.Domain.Budgets;
using Rpms.Domain.Calls;
using Rpms.Domain.Decisions;
using Rpms.Domain.Enums;
using Rpms.Domain.History;
using Rpms.Domain.Milestones;
using Rpms.Domain.Organisations;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;
using Rpms.Domain.Researchers;
using Rpms.Domain.Reviews;
using Rpms.Infrastructure.Identity;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Infrastructure.Seed;

/// <summary>
/// Minimal Seed Data of SRS 5.3 (Gate 1): demo accounts, the 5 units, 1 PUBLISHED call and 2 ACTIVE projects.
/// Runs only when "SeedData:DemoPassword" is configured (User Secrets / App Settings), because the demo
/// passwords are never committed. The roles must already exist (IdentitySeeder).
/// </summary>
public static class DbInitializer
{
    public const string PasswordKey = "SeedData:DemoPassword";

    /// <summary>Same code as in xml/proposal_valid_sample.xml, so the sample can be imported (E2E-04).</summary>
    public const string CallCode = "CALL-2026-01";

    private const int OpenDaysBeforeStart = 60;
    private const string EmailDomain = "@rpms.edu.vn";
    private const string PiEmail = "an.nguyen" + EmailDomain;
    private const string MemberEmail = "binh.tran" + EmailDomain;
    private const string OfficeEmail = "office" + EmailDomain;
    private const string CommitteeEmail = "committee1" + EmailDomain;
    private const string FirstReviewerEmail = "reviewer1" + EmailDomain;
    private const string SecondReviewerEmail = "reviewer2" + EmailDomain;

    private sealed record ProposalPlan(
        string Title,
        ResearchField Field,
        int DurationMonths,
        (BudgetCategory Category, decimal Amount)[] Budget,
        string[] Keywords,
        (string Code, string Title, int TargetMonth, int CompletionPct)[] Milestones);

    private static readonly ProposalPlan FirstPlan = new(
        "Deep learning for quality inspection of printed circuit boards",
        ResearchField.EngineeringTechnology,
        18,
        [(BudgetCategory.Personnel, 250_000_000m), (BudgetCategory.Equipment, 150_000_000m), (BudgetCategory.Publication, 50_000_000m)],
        ["deep learning", "computer vision", "quality inspection"],
        [("M1", "Image dataset collection and labelling", 1, 100), ("M2", "Model training and evaluation", 6, 40), ("M3", "Pilot deployment and final report", 18, 0)]);

    // M1 is due after one month and has no progress, so the data always holds one overdue milestone.
    private static readonly ProposalPlan SecondPlan = new(
        "Low-cost sensor network for campus air quality monitoring",
        ResearchField.NaturalSciences,
        12,
        [(BudgetCategory.Personnel, 120_000_000m), (BudgetCategory.Equipment, 130_000_000m), (BudgetCategory.Materials, 50_000_000m)],
        ["air quality", "sensor network", "internet of things"],
        [("M1", "Sensor prototype", 1, 0), ("M2", "Campus deployment and data report", 12, 0)]);

    public static async Task SeedDemoDataAsync(
        this IServiceProvider services,
        IConfiguration configuration,
        SeedContent? content = null,
        CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DbInitializer));

        var password = configuration[PasswordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("Seed Data skipped: {Key} is not configured.", PasswordKey);
            return;
        }

        var db = provider.GetRequiredService<RpmsDbContext>();
        var now = provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now.AddHours(7)); // Vietnam time (BR-04)

        // Projects started two months ago, so expenses can be recorded against them.
        var startDate = new DateOnly(today.Year, today.Month, 1).AddMonths(-2);

        // "Empty database" (SRS 5.3): never add to units or a call somebody created by hand.
        if (!await db.Organisations.AnyAsync(ct) && !await db.Calls.AnyAsync(c => c.Code == CallCode, ct))
        {
            var users = provider.GetRequiredService<UserManager<AppUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await SeedMasterDataAsync(db, users, password, startDate, today, now, ct);
            await transaction.CommitAsync(ct);
            logger.LogInformation("Seed Data: accounts, units and call {Call} created.", CallCode);
        }

        content ??= HandWrittenSeedContent.Value;
        if (!content.IsComplete)
        {
            logger.LogWarning(
                "Seed Data: the 2 ACTIVE projects were skipped. A team member must write the review and decision values in HandWrittenSeedContent.cs.");
            return;
        }

        // Only into the seeded call, and only while there is no project yet.
        var call = await db.Calls.Include(c => c.Criteria).SingleOrDefaultAsync(c => c.Code == CallCode, ct);
        if (await db.Projects.AnyAsync(ct))
        {
            return;
        }

        // The second reviewer only exists when this class seeded the database and nobody changed the data since.
        if (call is null || call.Criteria.Count != 3
            || !await db.Reviewers.AnyAsync(r => r.Researcher!.Email == SecondReviewerEmail, ct))
        {
            logger.LogWarning(
                "Seed Data: the database holds other data, so nothing was added. Drop the database to load the Seed Data.");
            return;
        }

        // The values may be written days after the call was seeded, so the dates follow the call, not today.
        startDate = call.OpenDate.AddDays(OpenDaysBeforeStart);

        await using var projectTransaction = await db.Database.BeginTransactionAsync(ct);
        await SeedProjectAsync(db, call, FirstPlan, content.FirstProject, startDate, 1, ct);
        await SeedProjectAsync(db, call, SecondPlan, content.SecondProject, startDate, 2, ct);
        await projectTransaction.CommitAsync(ct);
        logger.LogInformation("Seed Data: 2 ACTIVE projects created.");
    }

    private static async Task SeedMasterDataAsync(
        RpmsDbContext db,
        UserManager<AppUser> users,
        string password,
        DateOnly startDate,
        DateOnly today,
        DateTime now,
        CancellationToken ct)
    {
        Organisation Unit(string code, string name, OrgType type) => new() { Code = code, Name = name, OrgType = type };

        var fit = Unit("FIT", "Faculty of Information Technology", OrgType.Faculty);
        var fme = Unit("FME", "Faculty of Mechanical Engineering", OrgType.Faculty);
        var fee = Unit("FEE", "Faculty of Electrical and Electronic Engineering", OrgType.Faculty);
        var iast = Unit("IAST", "Institute of Applied Science and Technology", OrgType.Institute);
        var external = Unit("EXT", "External partner organisation", OrgType.External);
        db.Organisations.AddRange(fit, fme, fee, iast, external);
        await db.SaveChangesAsync(ct);

        await EnsureUserAsync(users, "admin" + EmailDomain, password, Roles.Admin);

        async Task<Researcher> PersonAsync(string email, string fullName, Organisation unit, string? role)
        {
            var userId = role is null ? (int?)null : (await EnsureUserAsync(users, email, password, role)).Id;
            var researcher = new Researcher { Email = email, FullName = fullName, OrgId = unit.OrgId, UserId = userId };
            db.Researchers.Add(researcher);
            return researcher;
        }

        await PersonAsync(PiEmail, "Nguyễn Văn An", fit, Roles.PrincipalInvestigator);
        await PersonAsync(MemberEmail, "Trần Thị Bình", fit, Roles.Researcher);
        await PersonAsync("chau.le" + EmailDomain, "Lê Minh Châu", fme, role: null); // co-investigator of the XML sample
        await PersonAsync(OfficeEmail, "Phạm Thu Hà", iast, Roles.ResearchOffice);
        await PersonAsync(CommitteeEmail, "Đỗ Quang Huy", iast, Roles.Committee);
        var firstReviewer = await PersonAsync(FirstReviewerEmail, "Vũ Thị Lan", fme, Roles.Reviewer);
        var secondReviewer = await PersonAsync(SecondReviewerEmail, "Hoàng Đức Mạnh", fee, Roles.Reviewer);
        await db.SaveChangesAsync(ct);

        db.Reviewers.AddRange(
            new Reviewer { ResearcherId = firstReviewer.ResearcherId, ExpertiseAreas = "Machine vision, automation", MaxQuota = 5 },
            new Reviewer { ResearcherId = secondReviewer.ResearcherId, ExpertiseAreas = "Embedded systems, sensors", MaxQuota = 5 });

        var officeId = (await users.FindByEmailAsync(OfficeEmail))!.Id;
        var committeeId = (await users.FindByEmailAsync(CommitteeEmail))!.Id;
        var openDate = startDate.AddDays(-OpenDaysBeforeStart);
        var call = new Call
        {
            Code = CallCode,
            Title = "University-level research projects",
            FiscalYear = today.Year,
            OpenDate = openDate,
            CloseDate = today.AddDays(60),
            MaxBudget = 500_000_000m,
            Status = CallStatus.Published,
            CreatedAt = VietnamNine(openDate.AddDays(-7)),
            Criteria =
            [
                new Criterion { Name = "Scientific merit", WeightPercent = 40, MaxScore = 10 },
                new Criterion { Name = "Feasibility", WeightPercent = 35, MaxScore = 10 },
                new Criterion { Name = "Budget justification", WeightPercent = 25, MaxScore = 5 },
            ],
            Committee = [new CallCommittee { UserId = committeeId }],
        };
        db.Calls.Add(call);
        await db.SaveChangesAsync(ct);

        db.WorkflowStatusHistory.AddRange(
            History(WorkflowEntityType.Call, call.CallId, null, CallStatus.Draft, officeId, call.CreatedAt),
            History(WorkflowEntityType.Call, call.CallId, CallStatus.Draft, CallStatus.Published, officeId, VietnamNine(openDate)));
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedProjectAsync(
        RpmsDbContext db,
        Call call,
        ProposalPlan plan,
        SeedProjectContent content,
        DateOnly startDate,
        int sequence,
        CancellationToken ct)
    {
        var criteria = call.Criteria.OrderBy(c => c.CriterionId).ToList();
        var requested = plan.Budget.Sum(i => i.Amount);
        var approved = content.Decision.ApprovedBudget!.Value;
        if (approved <= 0 || approved > requested)
        {
            throw new InvalidOperationException(
                $"Seed project {sequence}: ApprovedBudget must be more than 0 and at most {requested:0}.");
        }

        var pi = await db.Researchers.SingleAsync(r => r.Email == PiEmail, ct);
        var member = await db.Researchers.SingleAsync(r => r.Email == MemberEmail, ct);
        var officeId = await UserIdAsync(db, OfficeEmail, ct);
        var committeeId = await UserIdAsync(db, CommitteeEmail, ct);

        var createdAt = VietnamNine(startDate.AddDays(-45));
        var submittedAt = VietnamNine(startDate.AddDays(-40));
        var assignedAt = VietnamNine(startDate.AddDays(-30));
        var reviewedAt = VietnamNine(startDate.AddDays(-15));
        var decidedAt = VietnamNine(startDate.AddDays(-10));

        var proposal = new Proposal
        {
            CallId = call.CallId,
            OrgId = pi.OrgId,
            Title = plan.Title,
            ResearchField = plan.Field,
            DurationMonths = plan.DurationMonths,
            RequestedBudget = requested,
            Status = ProposalStatus.Approved,
            CreatedAt = createdAt,
            SubmittedAt = submittedAt,
            UpdatedAt = decidedAt,
            Members =
            [
                new ProposalMember { ResearcherId = pi.ResearcherId, IsPi = true },
                new ProposalMember { ResearcherId = member.ResearcherId },
            ],
            Keywords = plan.Keywords.Select(k => new ProposalKeyword { Keyword = k }).ToList(),
            Milestones = plan.Milestones
                .Select(m => new ProposalMilestone { Code = m.Code, Title = m.Title, TargetMonth = m.TargetMonth })
                .ToList(),
            BudgetItems = plan.Budget
                .Select(i => new ProposalBudgetItem { Category = i.Category, Amount = i.Amount })
                .ToList(),
        };
        db.Proposals.Add(proposal);
        await db.SaveChangesAsync(ct);

        var reviews = new List<(Review Review, int UserId)>();
        foreach (var (email, written) in new[] { (FirstReviewerEmail, content.FirstReview), (SecondReviewerEmail, content.SecondReview) })
        {
            if (written.Scores!.Count != criteria.Count
                || criteria.Where((c, i) => written.Scores[i] < 0 || written.Scores[i] > c.MaxScore).Any())
            {
                throw new InvalidOperationException(
                    $"Seed project {sequence}: each review needs {criteria.Count} scores between 0 and the criterion's max_score.");
            }

            var reviewer = await db.Reviewers.SingleAsync(r => r.Researcher!.Email == email, ct);
            var review = new Review
            {
                ProposalId = proposal.ProposalId,
                ReviewerId = reviewer.ReviewerId,
                RoundNo = 1,
                Status = ReviewStatus.Submitted,
                AssignedAt = assignedAt,
                DueDate = DateOnly.FromDateTime(assignedAt).AddDays(14),
                CoiConfirmedAt = assignedAt.AddDays(1),
                SubmittedAt = reviewedAt,
                Comments = written.Comments,
                Recommendation = written.Recommendation,
                TotalScore = ReviewScoring.Total(criteria.Select((c, i) => (written.Scores[i], c.MaxScore, c.WeightPercent))),
                Scores = criteria.Select((c, i) => new ReviewScore { CriterionId = c.CriterionId, Score = written.Scores[i] }).ToList(),
            };
            db.Reviews.Add(review);
            reviews.Add((review, await UserIdAsync(db, email, ct)));
        }

        var endDate = ProjectPlan.EndDate(startDate, plan.DurationMonths);
        var project = new Project
        {
            ProposalId = proposal.ProposalId,
            OrgId = proposal.OrgId,
            ProjectCode = $"RPMS-{startDate.Year}-{sequence:000}",
            StartDate = startDate,
            EndDate = endDate,
        };
        db.Projects.Add(project);
        db.Decisions.Add(new Decision
        {
            ProposalId = proposal.ProposalId,
            RoundNo = 1,
            CommitteeUserId = committeeId,
            Outcome = DecisionOutcome.Approved,
            ApprovedBudget = approved,
            ProjectStartDate = startDate,
            Rationale = content.Decision.Rationale,
            DecidedAt = decidedAt,
        });
        await db.SaveChangesAsync(ct);

        db.Milestones.AddRange(plan.Milestones.Select(m =>
        {
            var due = ProjectPlan.MilestoneDueDate(startDate, m.TargetMonth, endDate);
            return new Milestone
            {
                ProjectId = project.ProjectId,
                Code = m.Code,
                Title = m.Title,
                DueDate = due,
                CompletionPct = m.CompletionPct,
                Status = m.CompletionPct switch
                {
                    100 => MilestoneStatus.Completed,
                    > 0 => MilestoneStatus.InProgress,
                    _ => MilestoneStatus.Planned,
                },
                CompletedAt = m.CompletionPct == 100 ? VietnamNine(due) : null,
            };
        }));
        db.Budgets.AddRange(ProjectPlan.ScaleBudget(plan.Budget, approved)
            .Select(l => new Budget { ProjectId = project.ProjectId, Category = l.Category, PlannedAmount = l.Amount }));

        var piUserId = pi.UserId!.Value;
        var id = proposal.ProposalId;
        db.WorkflowStatusHistory.AddRange(
            History(WorkflowEntityType.Proposal, id, null, ProposalStatus.Draft, piUserId, createdAt),
            History(WorkflowEntityType.Proposal, id, ProposalStatus.Draft, ProposalStatus.Submitted, piUserId, submittedAt),
            History(WorkflowEntityType.Proposal, id, ProposalStatus.Submitted, ProposalStatus.UnderReview, officeId, assignedAt));
        foreach (var (review, userId) in reviews)
        {
            db.WorkflowStatusHistory.AddRange(
                History(WorkflowEntityType.Review, review.ReviewId, null, ReviewStatus.Assigned, officeId, assignedAt),
                History(WorkflowEntityType.Review, review.ReviewId, ReviewStatus.Assigned, ReviewStatus.Submitted, userId, reviewedAt));
        }

        db.WorkflowStatusHistory.AddRange(
            History(WorkflowEntityType.Proposal, id, ProposalStatus.UnderReview, ProposalStatus.Approved, committeeId, decidedAt),
            History(WorkflowEntityType.Project, project.ProjectId, null, ProjectStatus.Active, committeeId, decidedAt));
        await db.SaveChangesAsync(ct);
    }

    private static async Task<AppUser> EnsureUserAsync(UserManager<AppUser> users, string email, string password, string role)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            Check(await users.CreateAsync(user, password), $"create {email}");
        }

        if (!await users.IsInRoleAsync(user, role))
        {
            Check(await users.AddToRoleAsync(user, role), $"add {email} to {role}");
        }

        return user;

        static void Check(IdentityResult result, string action)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Seed Data could not {action}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
            }
        }
    }

    private static Task<int> UserIdAsync(RpmsDbContext db, string email, CancellationToken ct) =>
        db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync(ct);

    /// <summary>09:00 Vietnam time on the given day, as UTC.</summary>
    private static DateTime VietnamNine(DateOnly date) => date.ToDateTime(new TimeOnly(2, 0), DateTimeKind.Utc);

    // Seeding has no signed-in user, so history rows are written directly instead of through IStatusHistoryService.
    private static WorkflowStatusHistory History<TStatus>(
        WorkflowEntityType type, int entityId, TStatus? from, TStatus to, int changedBy, DateTime changedAt)
        where TStatus : struct, Enum => new()
        {
            EntityType = type,
            EntityId = entityId,
            FromStatus = from is null ? null : SnakeCase.ToUpper(from.Value.ToString()),
            ToStatus = SnakeCase.ToUpper(to.ToString()),
            ChangedBy = changedBy,
            ChangedAt = changedAt,
        };
}
