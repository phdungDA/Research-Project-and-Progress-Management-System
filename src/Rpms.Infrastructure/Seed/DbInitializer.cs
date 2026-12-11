using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rpms.Domain;
using Rpms.Domain.Budgets;
using Rpms.Domain.Calls;
using Rpms.Domain.Decisions;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;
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
/// Seed Data of SRS 5.3, designed in docs/seed-data.md. Runs only when "SeedData:DemoPassword" is configured
/// (User Secrets / App Settings), because the demo passwords are never committed. The roles must already exist
/// (IdentitySeeder). Accounts, units, calls and the proposals without review values are loaded into an empty
/// database; each other proposal is added once a team member has written its values (SRS 10.2).
/// </summary>
public static class DbInitializer
{
    public const string PasswordKey = "SeedData:DemoPassword";

    /// <summary>Same code as in xml/proposal_valid_sample.xml, so the sample can be imported (E2E-04).</summary>
    public const string CallCode = "CALL-2026-01";

    private const string EmailDomain = "@rpms.edu.vn";
    private const string Office = "office";
    private const string Chair = "committee1";

    private static readonly (string Name, string FullName, string Unit, string Role)[] People =
    [
        ("an.nguyen", "Nguyễn Văn An", "FIT", Roles.PrincipalInvestigator),
        ("pi2", "Ngô Thị Mai", "FME", Roles.PrincipalInvestigator),
        ("pi3", "Bùi Văn Khoa", "FEE", Roles.PrincipalInvestigator),
        ("binh.tran", "Trần Thị Bình", "FIT", Roles.Researcher),
        ("dung.bui", "Bùi Tiến Dũng", "FME", Roles.Researcher),
        ("mai.do", "Đỗ Thị Mai", "FEE", Roles.Researcher),
        ("son.ly", "Lý Hoàng Sơn", "IAST", Roles.Researcher),
        (Office, "Phạm Thu Hà", "IAST", Roles.ResearchOffice),
        (Chair, "Đỗ Quang Huy", "IAST", Roles.Committee),
        ("committee2", "Trịnh Thị Ngọc", "IAST", Roles.Committee),
        ("committee3", "Phan Văn Lâm", "FME", Roles.Committee),
        ("reviewer1", "Vũ Thị Lan", "FME", Roles.Reviewer),
        ("reviewer2", "Hoàng Đức Mạnh", "FEE", Roles.Reviewer),
        ("reviewer3", "Đặng Minh Tú", "IAST", Roles.Reviewer),
        // Same faculty as an.nguyen: shows COI blocking.
        ("reviewer4", "Lương Thị Hoa", "FIT", Roles.Reviewer),
    ];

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

        // "Empty database" (SRS 5.3): never add to units or a call somebody created by hand.
        if (!await db.Organisations.AnyAsync(ct) && !await db.Calls.AnyAsync(c => c.Code == CallCode, ct))
        {
            var users = provider.GetRequiredService<UserManager<AppUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await SeedMasterDataAsync(db, users, password, today, ct);
            var loader = await Loader.CreateAsync(db, ct);
            foreach (var plan in SeedPlan.Proposals.Where(SeedPlan.NeedsNoContent))
            {
                await loader.AddAsync(plan, null, ct);
            }

            await transaction.CommitAsync(ct);
            logger.LogInformation("Seed Data: accounts, units, calls and the proposals without review values created.");
        }

        // The other proposals only go into a database this class seeded and nobody changed since.
        if (await db.Calls.CountAsync(
                c => (c.Code == CallCode || c.Code == SeedPlan.OldCallCode) && c.Criteria.Count == 3, ct) < 2
            || !await db.Reviewers.AnyAsync(r => r.Researcher!.Email == "reviewer4" + EmailDomain, ct))
        {
            logger.LogWarning(
                "Seed Data: the database holds other data, so nothing was added. Drop the database to load the Seed Data.");
            return;
        }

        content ??= HandWrittenSeedContent.Value;
        var skipped = new List<int>();
        Loader? later = null;
        foreach (var plan in SeedPlan.Proposals.Where(p => !SeedPlan.NeedsNoContent(p)))
        {
            if (await db.Proposals.AnyAsync(p => p.Title == plan.Title, ct))
            {
                continue;
            }

            if (!content.Proposals.TryGetValue(plan.Number, out var values) || !IsComplete(plan, values))
            {
                skipped.Add(plan.Number);
                continue;
            }

            later ??= await Loader.CreateAsync(db, ct);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await later.AddAsync(plan, values, ct);
            await transaction.CommitAsync(ct);
        }

        if (skipped.Count > 0)
        {
            logger.LogWarning(
                "Seed Data: proposals {Numbers} were skipped. A team member must write their values in HandWrittenSeedContent.cs.",
                string.Join(", ", skipped));
        }
    }

    private static bool IsComplete(SeedProposal plan, SeedProposalContent values)
    {
        static bool Round(SeedRound? r, bool approved) =>
            r is { FirstReview.IsComplete: true, SecondReview.IsComplete: true }
            && !string.IsNullOrWhiteSpace(r.Decision.Rationale)
            && (!approved || r.Decision.ApprovedBudget is not null);

        var evaluated = plan.Project is ProjectStatus.Evaluated or ProjectStatus.Closed;
        return Round(values.Final, plan.Status == ProposalStatus.Approved)
            && (plan.Number != 5 || Round(values.Earlier, approved: false))
            && (!evaluated
                || (values.Evaluation?.Score is not null && !string.IsNullOrWhiteSpace(values.Evaluation.Comments)));
    }

    private static async Task SeedMasterDataAsync(
        RpmsDbContext db, UserManager<AppUser> users, string password, DateOnly today, CancellationToken ct)
    {
        Organisation Unit(string code, string name, OrgType type) => new() { Code = code, Name = name, OrgType = type };

        Organisation[] units =
        [
            Unit("FIT", "Faculty of Information Technology", OrgType.Faculty),
            Unit("FME", "Faculty of Mechanical Engineering", OrgType.Faculty),
            Unit("FEE", "Faculty of Electrical and Electronic Engineering", OrgType.Faculty),
            Unit("IAST", "Institute of Applied Science and Technology", OrgType.Institute),
            Unit("EXT", "External partner organisation", OrgType.External),
        ];
        db.Organisations.AddRange(units);
        await db.SaveChangesAsync(ct);
        int UnitId(string code) => units.Single(u => u.Code == code).OrgId;

        await EnsureUserAsync(users, "admin" + EmailDomain, password, Roles.Admin);

        var researchers = new Dictionary<string, Researcher>();
        foreach (var (name, fullName, unit, role) in People)
        {
            var email = name + EmailDomain;
            var user = await EnsureUserAsync(users, email, password, role);
            researchers[name] = new Researcher { Email = email, FullName = fullName, OrgId = UnitId(unit), UserId = user.Id };
        }

        db.Researchers.AddRange(researchers.Values);
        // A co-investigator of the XML sample who has no account.
        db.Researchers.Add(new Researcher { Email = "chau.le" + EmailDomain, FullName = "Lê Minh Châu", OrgId = UnitId("FME") });
        await db.SaveChangesAsync(ct);

        string[] expertise =
        [
            "Machine vision, automation", "Embedded systems, sensors", "Environmental and health sciences",
            "Software engineering, social surveys",
        ];
        db.Reviewers.AddRange(expertise.Select((areas, i) => new Reviewer
        {
            ResearcherId = researchers[$"reviewer{i + 1}"].ResearcherId, ExpertiseAreas = areas, MaxQuota = 5,
        }));

        var officeId = researchers[Office].UserId!.Value;
        int[] committee = [.. new[] { Chair, "committee2", "committee3" }.Select(n => researchers[n].UserId!.Value)];
        var month = new DateOnly(today.Year, today.Month, 1);
        var recentStart = month.AddMonths(-2);
        var oldStart = month.AddMonths(-14);

        Call NewCall(
            string code, string title, int year, DateOnly open, DateOnly close, CallStatus status, int lastWeight = 25) => new()
        {
            Code = code,
            Title = title,
            FiscalYear = year,
            OpenDate = open,
            CloseDate = close,
            MaxBudget = 500_000_000m,
            Status = status,
            // The draft call opens in the future, but it was created before today.
            CreatedAt = VietnamNine(Min(open.AddDays(-7), today.AddDays(-1))),
            Criteria =
            [
                new Criterion { Name = "Scientific merit", WeightPercent = 40, MaxScore = 10 },
                new Criterion { Name = "Feasibility", WeightPercent = 35, MaxScore = 10 },
                new Criterion { Name = "Budget justification", WeightPercent = lastWeight, MaxScore = 5 },
            ],
            Committee = committee.Select(id => new CallCommittee { UserId = id }).ToList(),
        };

        Call[] calls =
        [
            NewCall(SeedPlan.OldCallCode, "University-level research projects, previous round", today.Year - 1,
                oldStart.AddDays(-90), oldStart.AddDays(-35), CallStatus.Closed),
            NewCall(CallCode, "University-level research projects", today.Year,
                recentStart.AddDays(-60), today.AddDays(60), CallStatus.Published),
            NewCall("CALL-2026-02", "Research projects for young lecturers", today.Year,
                today.AddDays(-45), today.AddDays(90), CallStatus.Published),
            // The weights sum to 90, so publishing it shows the BR-06 error.
            NewCall("CALL-2027-01", "Research projects of next year", today.Year + 1,
                today.AddDays(180), today.AddDays(240), CallStatus.Draft, lastWeight: 15),
        ];
        db.Calls.AddRange(calls);
        await db.SaveChangesAsync(ct);

        foreach (var call in calls)
        {
            db.WorkflowStatusHistory.Add(
                History<CallStatus>(WorkflowEntityType.Call, call.CallId, null, CallStatus.Draft, officeId, call.CreatedAt));
            if (call.Status != CallStatus.Draft)
            {
                db.WorkflowStatusHistory.Add(History<CallStatus>(WorkflowEntityType.Call, call.CallId,
                    CallStatus.Draft, CallStatus.Published, officeId, VietnamNine(call.OpenDate)));
            }

            if (call.Status == CallStatus.Closed)
            {
                db.WorkflowStatusHistory.Add(History<CallStatus>(WorkflowEntityType.Call, call.CallId,
                    CallStatus.Published, CallStatus.Closed, officeId, VietnamNine(call.CloseDate.AddDays(1))));
            }
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Writes one seeded proposal with everything that follows from its status.</summary>
    private sealed class Loader
    {
        private readonly RpmsDbContext _db;
        private readonly Dictionary<string, Researcher> _people;
        private readonly Dictionary<string, Call> _calls;
        private readonly Dictionary<int, int> _reviewerIds;

        /// <summary>The day the calls were seeded; every date follows it, however late the values are written.</summary>
        private readonly DateOnly _today;

        private Loader(
            RpmsDbContext db,
            Dictionary<string, Researcher> people,
            Dictionary<string, Call> calls,
            Dictionary<int, int> reviewerIds)
        {
            (_db, _people, _calls, _reviewerIds) = (db, people, calls, reviewerIds);
            _today = calls[CallCode].CloseDate.AddDays(-60);
        }

        public static async Task<Loader> CreateAsync(RpmsDbContext db, CancellationToken ct)
        {
            var researchers = await db.Researchers.AsNoTracking()
                .Where(r => r.Email.EndsWith(EmailDomain)).ToListAsync(ct);
            var people = researchers.ToDictionary(r => r.Email[..^EmailDomain.Length]);
            var calls = await db.Calls.AsNoTracking().Include(c => c.Criteria)
                .Where(c => c.Code.StartsWith("CALL-202")).ToDictionaryAsync(c => c.Code, ct);
            var reviewers = await db.Reviewers.AsNoTracking().ToListAsync(ct);
            var reviewerIds = Enumerable.Range(1, 4).ToDictionary(
                n => n, n => reviewers.Single(r => r.ResearcherId == people[$"reviewer{n}"].ResearcherId).ReviewerId);
            return new Loader(db, people, calls, reviewerIds);
        }

        private int UserId(string name) => _people[name].UserId!.Value;

        public async Task AddAsync(SeedProposal plan, SeedProposalContent? values, CancellationToken ct)
        {
            var call = _calls[plan.CallCode];
            var pi = _people[plan.Pi];
            var member = plan.Pi switch { "pi2" => "dung.bui", "pi3" => "mai.do", _ => "binh.tran" };
            var month = new DateOnly(_today.Year, _today.Month, 1);
            var start = month.AddMonths(plan.CallCode == SeedPlan.OldCallCode ? -14 : -2);

            // When the proposal was (last) submitted; decided proposals are anchored on the project start.
            var submitted = plan.Status switch
            {
                ProposalStatus.Approved or ProposalStatus.Rejected => start.AddDays(-40),
                ProposalStatus.RevisionRequired => _today.AddDays(-40),
                ProposalStatus.UnderReview => _today.AddDays(-20),
                _ => _today.AddDays(-5),
            };
            var secondRound = plan.Number == 5;
            var created = plan.Status is ProposalStatus.Draft or ProposalStatus.Cancelled
                ? _today.AddDays(-30)
                : submitted.AddDays(secondRound ? -45 : -5);

            var proposal = new Proposal
            {
                CallId = call.CallId,
                OrgId = pi.OrgId,
                Title = plan.Title,
                ResearchField = plan.Field,
                DurationMonths = plan.DurationMonths,
                RequestedBudget = plan.Budget.Sum(i => i.Amount),
                Status = plan.Status,
                RoundNo = secondRound ? 2 : 1,
                CreatedAt = VietnamNine(created),
                UpdatedAt = VietnamNine(created),
                Members =
                [
                    new ProposalMember { ResearcherId = pi.ResearcherId, IsPi = true },
                    new ProposalMember { ResearcherId = _people[member].ResearcherId },
                ],
                Keywords = plan.Keywords.Select(k => new ProposalKeyword { Keyword = k }).ToList(),
                Milestones = plan.Milestones
                    .Select(m => new ProposalMilestone { Code = m.Code, Title = m.Title, TargetMonth = m.TargetMonth })
                    .ToList(),
                BudgetItems = plan.Budget
                    .Select(i => new ProposalBudgetItem { Category = i.Category, Amount = i.Amount })
                    .ToList(),
            };
            _db.Proposals.Add(proposal);
            await _db.SaveChangesAsync(ct);
            Log<ProposalStatus>(WorkflowEntityType.Proposal, proposal.ProposalId, null, ProposalStatus.Draft,
                UserId(plan.Pi), created);

            switch (plan.Status)
            {
                case ProposalStatus.Draft:
                    break;
                case ProposalStatus.Cancelled:
                    Move(proposal, ProposalStatus.Draft, ProposalStatus.Cancelled, UserId(plan.Pi), _today.AddDays(-25));
                    break;
                case ProposalStatus.Submitted:
                    Submit(proposal, plan, ProposalStatus.Draft, submitted);
                    break;
                case ProposalStatus.UnderReview:
                    Submit(proposal, plan, ProposalStatus.Draft, submitted);
                    await OpenReviewsAsync(proposal, plan, ct);
                    break;
                default:
                    var from = ProposalStatus.Draft;
                    if (secondRound)
                    {
                        var first = start.AddDays(-80);
                        Submit(proposal, plan, from, first);
                        await DecidedRoundAsync(proposal, plan, call, values!.Earlier!, 1, ProposalStatus.RevisionRequired,
                            null, first.AddDays(5), first.AddDays(15), first.AddDays(20), ct);
                        from = ProposalStatus.RevisionRequired;
                    }

                    Submit(proposal, plan, from, submitted);
                    var approved = plan.Status == ProposalStatus.Approved;
                    var recent = plan.Status == ProposalStatus.RevisionRequired;
                    var assigned = recent ? _today.AddDays(-30) : start.AddDays(-30);
                    var reviewed = recent ? _today.AddDays(-20) : start.AddDays(-15);
                    var decided = recent ? _today.AddDays(-10) : start.AddDays(-10);
                    await DecidedRoundAsync(proposal, plan, call, values!.Final, proposal.RoundNo, plan.Status,
                        approved ? start : null, assigned, reviewed, decided, ct);
                    if (approved)
                    {
                        await AddProjectAsync(proposal, plan, values, start, decided, member, ct);
                    }

                    break;
            }

            await _db.SaveChangesAsync(ct);
        }

        private void Submit(Proposal proposal, SeedProposal plan, ProposalStatus from, DateOnly on)
        {
            proposal.SubmittedAt = VietnamNine(on);
            Move(proposal, from, ProposalStatus.Submitted, UserId(plan.Pi), on);
        }

        private void Move(Proposal proposal, ProposalStatus from, ProposalStatus to, int by, DateOnly on)
        {
            proposal.UpdatedAt = VietnamNine(on);
            Log<ProposalStatus>(WorkflowEntityType.Proposal, proposal.ProposalId, from, to, by, on);
        }

        private Review NewReview(Proposal proposal, int reviewer, int round, DateOnly assigned) => new()
        {
            ProposalId = proposal.ProposalId,
            ReviewerId = _reviewerIds[reviewer],
            RoundNo = round,
            Status = ReviewStatus.Assigned,
            AssignedAt = VietnamNine(assigned),
            DueDate = assigned.AddDays(21),
        };

        /// <summary>Reviews still open; proposal 13 also has the one review declined for a conflict of interest.</summary>
        private async Task OpenReviewsAsync(Proposal proposal, SeedProposal plan, CancellationToken ct)
        {
            const int Decliner = 3;
            var assigned = _today.AddDays(-14);
            var declines = plan.Number == 13;
            int[] numbers = declines ? [.. plan.Reviewers!, Decliner] : plan.Reviewers!;
            var reviews = numbers.Select(n => (Number: n, Review: NewReview(proposal, n, 1, assigned))).ToList();
            if (declines)
            {
                var declined = reviews[^1].Review;
                declined.Status = ReviewStatus.Declined;
                declined.DeclineReason = DeclineReason.Coi;
                _db.CoiDeclarations.Add(new CoiDeclaration
                {
                    ReviewerId = declined.ReviewerId,
                    ProposalId = proposal.ProposalId,
                    DeclaredAt = VietnamNine(assigned.AddDays(1)),
                });
            }

            _db.Reviews.AddRange(reviews.Select(r => r.Review));
            Move(proposal, ProposalStatus.Submitted, ProposalStatus.UnderReview, UserId(Office), assigned);
            await _db.SaveChangesAsync(ct);

            foreach (var (number, review) in reviews)
            {
                Log<ReviewStatus>(WorkflowEntityType.Review, review.ReviewId, null, ReviewStatus.Assigned,
                    UserId(Office), assigned);
                if (review.Status == ReviewStatus.Declined)
                {
                    Log<ReviewStatus>(WorkflowEntityType.Review, review.ReviewId, ReviewStatus.Assigned,
                        ReviewStatus.Declined, UserId($"reviewer{number}"), assigned.AddDays(1));
                }
            }
        }

        private async Task DecidedRoundAsync(
            Proposal proposal, SeedProposal plan, Call call, SeedRound values, int round, ProposalStatus outcome,
            DateOnly? startDate, DateOnly assigned, DateOnly reviewed, DateOnly decided, CancellationToken ct)
        {
            var criteria = call.Criteria.OrderBy(c => c.CriterionId).ToList();
            var reviews = new List<(int Number, Review Review)>();
            foreach (var (number, written) in plan.Reviewers!.Zip([values.FirstReview, values.SecondReview]))
            {
                if (written.Scores!.Count != criteria.Count
                    || criteria.Where((c, i) => written.Scores[i] < 0 || written.Scores[i] > c.MaxScore).Any())
                {
                    throw new InvalidOperationException(
                        $"Seed proposal {plan.Number}: each review needs {criteria.Count} scores between 0 and the criterion's max_score.");
                }

                var review = NewReview(proposal, number, round, assigned);
                review.Status = ReviewStatus.Submitted;
                review.CoiConfirmedAt = VietnamNine(assigned.AddDays(1));
                review.SubmittedAt = VietnamNine(reviewed);
                review.Comments = written.Comments;
                review.Recommendation = written.Recommendation;
                review.TotalScore = ReviewScoring.Total(
                    criteria.Select((c, i) => (written.Scores[i], c.MaxScore, c.WeightPercent)));
                review.Scores = criteria
                    .Select((c, i) => new ReviewScore { CriterionId = c.CriterionId, Score = written.Scores[i] })
                    .ToList();
                reviews.Add((number, review));
            }

            _db.Reviews.AddRange(reviews.Select(r => r.Review));
            var approvedBudget = outcome == ProposalStatus.Approved ? values.Decision.ApprovedBudget : null;
            if (approvedBudget is { } amount && (amount <= 0 || amount > proposal.RequestedBudget))
            {
                throw new InvalidOperationException(
                    $"Seed proposal {plan.Number}: ApprovedBudget must be more than 0 and at most {proposal.RequestedBudget:0}.");
            }

            _db.Decisions.Add(new Decision
            {
                ProposalId = proposal.ProposalId,
                RoundNo = round,
                CommitteeUserId = UserId(Chair),
                Outcome = outcome switch
                {
                    ProposalStatus.Approved => DecisionOutcome.Approved,
                    ProposalStatus.Rejected => DecisionOutcome.Rejected,
                    _ => DecisionOutcome.RevisionRequired,
                },
                ApprovedBudget = approvedBudget,
                ProjectStartDate = startDate,
                Rationale = values.Decision.Rationale,
                DecidedAt = VietnamNine(decided),
            });
            Move(proposal, ProposalStatus.Submitted, ProposalStatus.UnderReview, UserId(Office), assigned);
            await _db.SaveChangesAsync(ct);

            foreach (var (number, review) in reviews)
            {
                Log<ReviewStatus>(WorkflowEntityType.Review, review.ReviewId, null, ReviewStatus.Assigned,
                    UserId(Office), assigned);
                Log<ReviewStatus>(WorkflowEntityType.Review, review.ReviewId, ReviewStatus.Assigned,
                    ReviewStatus.Submitted, UserId($"reviewer{number}"), reviewed);
            }

            Move(proposal, ProposalStatus.UnderReview, outcome, UserId(Chair), decided);
        }

        private async Task AddProjectAsync(
            Proposal proposal, SeedProposal plan, SeedProposalContent values, DateOnly start, DateOnly decided,
            string member, CancellationToken ct)
        {
            var end = ProjectPlan.EndDate(start, plan.DurationMonths);
            var prefix = $"RPMS-{start.Year}-";
            var codes = await _db.Projects.Where(p => p.ProjectCode.StartsWith(prefix))
                .Select(p => p.ProjectCode).ToListAsync(ct);
            var number = codes.Select(c => int.TryParse(c.AsSpan(prefix.Length), out var n) ? n : 0)
                .DefaultIfEmpty(0).Max() + 1;
            var status = plan.Project!.Value;
            var cancelled = status == ProjectStatus.Cancelled;
            var cancelDate = _today.AddDays(-60);

            var project = new Project
            {
                ProposalId = proposal.ProposalId,
                OrgId = proposal.OrgId,
                ProjectCode = $"{prefix}{number:000}",
                StartDate = start,
                EndDate = end,
                Status = status,
                CancelReason = cancelled ? "The principal investigator left the university." : null,
            };
            _db.Projects.Add(project);
            await _db.SaveChangesAsync(ct);
            Log<ProjectStatus>(WorkflowEntityType.Project, project.ProjectId, null, ProjectStatus.Active,
                UserId(Chair), decided);

            var milestones = plan.Milestones.Select(m =>
            {
                var due = ProjectPlan.MilestoneDueDate(start, m.TargetMonth, end);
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
                    CompletedAt = m.CompletionPct == 100 ? VietnamNine(Min(due, _today)) : null,
                };
            }).ToList();
            var budgets = ProjectPlan.ScaleBudget(plan.Budget, values.Final.Decision.ApprovedBudget!.Value)
                .Select(l => new Budget { ProjectId = project.ProjectId, Category = l.Category, PlannedAmount = l.Amount })
                .ToList();
            _db.Milestones.AddRange(milestones);
            _db.Budgets.AddRange(budgets);
            await _db.SaveChangesAsync(ct);

            // Work on the project stops when it is cancelled, ends, or reaches the seeding day.
            var lastDay = cancelled ? cancelDate : Min(end, _today);
            await AddDeliverablesAsync(project, milestones, member, lastDay, ct);
            await AddExpensesAsync(project, budgets, plan.Pi, member, lastDay, ct);

            if (status is ProjectStatus.Evaluated or ProjectStatus.Closed)
            {
                var score = values.Evaluation!.Score!.Value;
                if (score is < 0 or > 100)
                {
                    throw new InvalidOperationException($"Seed proposal {plan.Number}: the evaluation score is 0 to 100.");
                }

                var evaluated = end.AddDays(15);
                _db.FinalEvaluations.Add(new FinalEvaluation
                {
                    ProjectId = project.ProjectId,
                    CommitteeUserId = UserId(Chair),
                    Score = score,
                    Grade = FinalGrading.Of(score),
                    Comments = values.Evaluation.Comments,
                    EvaluatedAt = VietnamNine(evaluated),
                });
                Log<ProjectStatus>(WorkflowEntityType.Project, project.ProjectId, ProjectStatus.Active,
                    ProjectStatus.Evaluated, UserId(Chair), evaluated);
                if (status == ProjectStatus.Closed)
                {
                    Log<ProjectStatus>(WorkflowEntityType.Project, project.ProjectId, ProjectStatus.Evaluated,
                        ProjectStatus.Closed, UserId(Office), end.AddDays(30));
                }
            }
            else if (cancelled)
            {
                Log<ProjectStatus>(WorkflowEntityType.Project, project.ProjectId, ProjectStatus.Active,
                    ProjectStatus.Cancelled, UserId(Office), cancelDate);
            }
        }

        /// <summary>
        /// One verified deliverable per completed milestone; a running project also has one waiting or rejected.
        /// Only the rows: no file is uploaded to Blob storage (module C).
        /// </summary>
        private async Task AddDeliverablesAsync(
            Project project, List<Milestone> milestones, string member, DateOnly lastDay, CancellationToken ct)
        {
            var open = project.Status == ProjectStatus.Active
                ? milestones.FirstOrDefault(m => m.Status == MilestoneStatus.InProgress)
                : null;
            var rejectOpen = project.ProjectId % 2 == 0;
            var rows = milestones.Where(m => m.Status == MilestoneStatus.Completed || m == open).Select(m =>
            {
                var on = Min(m.DueDate, lastDay.AddDays(-3));
                var state = m != open ? DeliverableStatus.Verified
                    : rejectOpen ? DeliverableStatus.Rejected : DeliverableStatus.Submitted;
                var checkedByOffice = state != DeliverableStatus.Submitted;
                return new Deliverable
                {
                    ProjectId = project.ProjectId,
                    MilestoneId = m.MilestoneId,
                    Title = $"{m.Title}: report",
                    Type = DeliverableType.Report,
                    IsRequired = true,
                    BlobName = $"seed/{project.ProjectCode}/{m.Code}.pdf",
                    OriginalFileName = $"{project.ProjectCode}-{m.Code}.pdf",
                    Status = state,
                    RejectReason = state == DeliverableStatus.Rejected ? "The appendix with the raw data is missing." : null,
                    SubmittedBy = UserId(member),
                    SubmittedAt = VietnamNine(on),
                    VerifiedBy = checkedByOffice ? UserId(Office) : null,
                    VerifiedAt = checkedByOffice ? VietnamNine(on.AddDays(2)) : null,
                };
            }).ToList();
            _db.Deliverables.AddRange(rows);
            await _db.SaveChangesAsync(ct);

            foreach (var d in rows)
            {
                var on = DateOnly.FromDateTime(d.SubmittedAt);
                Log<DeliverableStatus>(WorkflowEntityType.Deliverable, d.DeliverableId, null, DeliverableStatus.Submitted,
                    UserId(member), on);
                if (d.Status != DeliverableStatus.Submitted)
                {
                    Log<DeliverableStatus>(WorkflowEntityType.Deliverable, d.DeliverableId, DeliverableStatus.Submitted,
                        d.Status, UserId(Office), on.AddDays(2));
                }
            }
        }

        /// <summary>
        /// Expenses spread from the start to <paramref name="lastDay"/>, each 10% of its line, so the approved total
        /// stays within every line (BR-03). A running project has the latest ones still pending.
        /// </summary>
        private async Task AddExpensesAsync(
            Project project, List<Budget> budgets, string pi, string member, DateOnly lastDay, CancellationToken ct)
        {
            var count = project.StartDate < _today.AddMonths(-6) ? 6 : 4;
            var span = lastDay.DayNumber - project.StartDate.DayNumber;
            var rows = new List<(Expense Expense, DateOnly RejectedOn)>();
            for (var i = 0; i < count; i++)
            {
                var date = project.StartDate.AddDays(span * i / count);
                var budget = budgets[i % budgets.Count];
                var fromEnd = count - i;
                var rejectedByCancel = project.Status == ProjectStatus.Cancelled && fromEnd <= 2;
                var status = (project.Status, fromEnd) switch
                {
                    (ProjectStatus.Active, 1) => ExpenseStatus.PendingPi,
                    (ProjectStatus.Active, 2) => ExpenseStatus.PendingRo,
                    (_, 3) => ExpenseStatus.Rejected,
                    _ when rejectedByCancel => ExpenseStatus.Rejected,
                    _ => ExpenseStatus.Approved,
                };
                var byMember = status == ExpenseStatus.PendingPi || i % 2 == 1;
                var approved = status == ExpenseStatus.Approved;
                rows.Add((new Expense
                {
                    BudgetId = budget.BudgetId,
                    Description = $"{budget.Category} costs, claim {i + 1}",
                    Amount = Math.Floor(budget.PlannedAmount * 0.1m / 1_000m) * 1_000m,
                    ExpenseDate = date,
                    InvoiceRef = $"INV-{project.ProjectCode}-{i + 1:00}",
                    Status = status,
                    CreatedBy = UserId(byMember ? member : pi),
                    PiConfirmedAt = byMember && status != ExpenseStatus.PendingPi ? VietnamNine(date) : null,
                    ApprovedBy = approved ? UserId(Office) : null,
                    ApprovedAt = approved ? VietnamNine(date) : null,
                    RejectReason = rejectedByCancel ? project.CancelReason
                        : status == ExpenseStatus.Rejected ? "The invoice does not match the amount." : null,
                }, rejectedByCancel ? lastDay : date));
            }

            _db.Expenses.AddRange(rows.Select(r => r.Expense));
            await _db.SaveChangesAsync(ct);

            foreach (var (expense, rejectedOn) in rows)
            {
                var byMember = expense.CreatedBy == UserId(member);
                var date = expense.ExpenseDate;
                Log<ExpenseStatus>(WorkflowEntityType.Expense, expense.ExpenseId, null,
                    byMember ? ExpenseStatus.PendingPi : ExpenseStatus.PendingRo, expense.CreatedBy, date);
                if (byMember && expense.Status != ExpenseStatus.PendingPi)
                {
                    Log<ExpenseStatus>(WorkflowEntityType.Expense, expense.ExpenseId, ExpenseStatus.PendingPi,
                        ExpenseStatus.PendingRo, UserId(pi), date);
                }

                if (expense.Status is ExpenseStatus.Approved or ExpenseStatus.Rejected)
                {
                    Log<ExpenseStatus>(WorkflowEntityType.Expense, expense.ExpenseId, ExpenseStatus.PendingRo,
                        expense.Status, UserId(Office), rejectedOn);
                }
            }
        }

        // Seeding has no signed-in user, so history rows are written directly instead of through IStatusHistoryService.
        private void Log<TStatus>(
            WorkflowEntityType type, int entityId, TStatus? from, TStatus to, int changedBy, DateOnly on)
            where TStatus : struct, Enum =>
            _db.WorkflowStatusHistory.Add(History(type, entityId, from, to, changedBy, VietnamNine(on)));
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

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    /// <summary>09:00 Vietnam time on the given day, as UTC.</summary>
    private static DateTime VietnamNine(DateOnly date) => date.ToDateTime(new TimeOnly(2, 0), DateTimeKind.Utc);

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
