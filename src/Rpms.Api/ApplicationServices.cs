using Rpms.Application.Calls;
using Rpms.Application.Proposals;

namespace Rpms.Api;

public static class ApplicationServices
{
    /// <summary>Registers the services of Rpms.Application that run on IRpmsDbContext only. Add one line per module.</summary>
    public static IServiceCollection AddRpmsApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<ICallService, CallService>();
        services.AddScoped<IProposalService, ProposalService>();
        return services;
    }
}
