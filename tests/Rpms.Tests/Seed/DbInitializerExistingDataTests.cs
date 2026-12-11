using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Contracts.Auth;
using Rpms.Domain.Calls;
using Rpms.Infrastructure.Persistence;
using Rpms.Infrastructure.Seed;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Seed;

/// <summary>A developer's database that already holds a call with the seeded code.</summary>
public class DbInitializerExistingDataTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    [Fact]
    public async Task Existing_data_is_left_alone_and_startup_does_not_fail()
    {
        _ = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        db.Calls.Add(new Call
        {
            Code = DbInitializer.CallCode, Title = "Created by hand", FiscalYear = 2026,
            OpenDate = new DateOnly(2026, 1, 1), CloseDate = new DateOnly(2026, 12, 31),
            MaxBudget = 1_000_000_000m, CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        await factory.Services.SeedDemoDataAsync(Config(factory.AdminPassword), SeedTestContent.Complete);

        Assert.False(await db.Organisations.AnyAsync());
        Assert.False(await db.Projects.AnyAsync());
    }

    internal static IConfiguration Config(string? password) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [DbInitializer.PasswordKey] = password })
        .Build();
}

/// <summary>The seeded data with the values committed in HandWrittenSeedContent, exactly as the API loads it.</summary>
public class DbInitializerRealContentTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string ImportUrl = "/api/v1/proposals/import-xml";

    [Fact]
    public async Task Committed_values_load_and_the_valid_XML_sample_can_be_imported()
    {
        var client = factory.CreateClient();

        // Fails here when a hand-written value is out of range, before it can stop anyone's API from starting.
        await factory.Services.SeedDemoDataAsync(DbInitializerExistingDataTests.Config(factory.AdminPassword));

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new LoginRequest("an.nguyen@rpms.edu.vn", factory.AdminPassword));
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "RPMS.slnx")))
        {
            directory = directory.Parent!;
        }

        using var form = new MultipartFormDataContent
        {
            {
                new ByteArrayContent(await File.ReadAllBytesAsync(Path.Combine(directory.FullName, "xml", "proposal_valid_sample.xml"))),
                "file",
                "proposal_valid_sample.xml"
            },
        };
        var response = await client.PostAsync(ImportUrl, form);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }
}
