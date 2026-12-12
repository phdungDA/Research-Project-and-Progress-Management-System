using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Application.Auth;
using Rpms.Application.Users;
using Rpms.Application.Proposals;
using Rpms.Infrastructure.Xml;
using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Infrastructure.Identity;
using Rpms.Infrastructure.Persistence;
using Rpms.Infrastructure.Reports;
using Rpms.Infrastructure.Storage;

namespace Rpms.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers RpmsDbContext (SQL Server) and exposes it to Application as IRpmsDbContext.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<RpmsDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IRpmsDbContext>(sp => sp.GetRequiredService<RpmsDbContext>());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IProposalXml, ProposalXml>();
        services.AddFileStorage();
        services.AddSingleton<Rpms.Application.Reports.IReportPdfRenderer, QuestPdfReportRenderer>();
        return services;
    }

    /// <summary>
    /// ASP.NET Core Identity with int keys and the SRS 4.3 rules: passwords of at least 8 characters with
    /// upper case, lower case and digits; lockout for 15 minutes after 5 failed attempts. Plus JWT creation.
    /// </summary>
    public static IServiceCollection AddRpmsIdentity(this IServiceCollection services, Action<JwtOptions> configureJwt)
    {
        services
            .AddIdentityCore<AppUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<RpmsDbContext>()
            .AddSignInManager();

        services.Configure(configureJwt);
        services.AddScoped<JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IRecordAccessService, RecordAccessService>();
        services.AddScoped<IStatusHistoryService, StatusHistoryService>();
        return services;
    }
}
