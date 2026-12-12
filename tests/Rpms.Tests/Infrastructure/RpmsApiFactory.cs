using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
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

    /// <summary>Folder of the files uploaded during this run, removed with the database.</summary>
    public string FilesPath => Path.Combine(Path.GetTempPath(), _databaseName);

    public string AdminEmail { get; } = "admin@rpms.test";

    public string AdminPassword { get; } = $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(12))}";

    /// <summary>The API's clock. Real time unless a test sets <see cref="TestClock.Now"/>; reset it afterwards.</summary>
    public TestClock Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
        builder.UseEnvironment("Testing");
        builder.UseSetting("Storage:LocalPath", FilesPath);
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

        if (Directory.Exists(FilesPath))
        {
            Directory.Delete(FilesPath, recursive: true);
        }

        await base.DisposeAsync();
    }
}

public sealed class TestClock : TimeProvider
{
    public DateTimeOffset? Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now ?? System.GetUtcNow();
}
