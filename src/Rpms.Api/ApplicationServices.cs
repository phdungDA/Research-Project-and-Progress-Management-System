using Rpms.Application.Budgets;
using Rpms.Application.Calls;
using Rpms.Application.Decisions;
using Rpms.Application.Deliverables;
using Rpms.Application.Expenses;
using Rpms.Application.History;
using Rpms.Application.Milestones;
using Rpms.Application.Projects;
using Rpms.Application.Organisations;
using Rpms.Application.Proposals;
using Rpms.Application.Researchers;
using Rpms.Application.Reports;
using Rpms.Application.Reviews;

namespace Rpms.Api;

public static class ApplicationServices
{
    /// <summary>Registers the services of Rpms.Application that run on IRpmsDbContext only. Add one line per module.</summary>
    public static IServiceCollection AddRpmsApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<ICallService, CallService>();
        services.AddScoped<IProposalService, ProposalService>();
        services.AddScoped<IOrganisationService, OrganisationService>();
        services.AddScoped<IResearcherService, ResearcherService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IDecisionService, DecisionService>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IHistoryService, HistoryService>();
        services.AddScoped<IMilestoneService, MilestoneService>();
        services.AddScoped<IBudgetService, BudgetService>();
        services.AddScoped<IDeliverableService, DeliverableService>();
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<IReportService, ReportService>();
        return services;
    }
}
