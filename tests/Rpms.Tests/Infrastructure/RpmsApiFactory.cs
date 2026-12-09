using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Tests.Infrastructure;

/// <summary>
/// Runs the real API in memory against its own LocalDB database, created by the migrations on startup
/// and dropped when the tests finish. Credentials are generated per run and never stored.
/// </summary>
public sealed class RpmsApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _databaseName = $"Rpms_Test_{Guid.NewGuid():N}";

    public string AdminEmail { get; } = "admin@rpms.test";

    public string AdminPassword { get; } = $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(12))}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Rpms",
            $@"Server=(localdb)\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;TrustServerCertificate=True");
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
        builder.UseSetting("SeedAdmin:Email", AdminEmail);
        builder.UseSetting("SeedAdmin:Password", AdminPassword);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<RpmsDbContext>().Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();
    }
}
