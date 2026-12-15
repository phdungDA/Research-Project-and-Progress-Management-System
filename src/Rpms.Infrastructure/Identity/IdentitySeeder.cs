using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Domain;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Infrastructure.Identity;

/// <summary>
/// Startup work: apply migrations (SRS 4.2 allows it on first start), make sure the 6 roles exist and,
/// when "SeedAdmin:Email" and "SeedAdmin:Password" are configured (User Secrets / App Settings),
/// create that Administrator account. Business Seed Data is loaded by DbInitializer (owner: B).
/// </summary>
public static class IdentitySeeder
{
    public static async Task InitialiseDatabaseAsync(this IServiceProvider services, IConfiguration configuration, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;

        if (configuration.GetValue("Database:MigrateOnStartup", true))
        {
            await provider.GetRequiredService<RpmsDbContext>().Database.MigrateAsync(ct);
        }

        var roleManager = provider.GetRequiredService<RoleManager<AppRole>>();
        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                EnsureSucceeded(await roleManager.CreateAsync(new AppRole(role)), $"create role {role}");
            }
        }

        var adminEmail = configuration["SeedAdmin:Email"];
        var adminPassword = configuration["SeedAdmin:Password"];
        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
        {
            var userManager = provider.GetRequiredService<UserManager<AppUser>>();
            if (await userManager.FindByEmailAsync(adminEmail) is null)
            {
                var admin = new AppUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
                EnsureSucceeded(await userManager.CreateAsync(admin, adminPassword), "create the seed admin");
                EnsureSucceeded(await userManager.AddToRoleAsync(admin, Roles.Admin), "add the seed admin to ROLE_ADM");
            }
        }
    }

    private static void EnsureSucceeded(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Could not {action}: {errors}");
        }
    }
}
