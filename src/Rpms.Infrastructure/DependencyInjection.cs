using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Application.Common;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers RpmsDbContext (SQL Server) and exposes it to Application as IRpmsDbContext.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<RpmsDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IRpmsDbContext>(sp => sp.GetRequiredService<RpmsDbContext>());
        return services;
    }
}
