using System.Security.Cryptography;
using System.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Rpms.Application.Deliverables;
using Rpms.Infrastructure.Storage;

namespace Rpms.Tests.Deliverables;

/// <summary>Which store is used, and the SAS link of the Azure one (signed offline, no account needed).</summary>
public class FileStorageTests
{
    private static readonly string ConnectionString =
        "DefaultEndpointsProtocol=https;AccountName=rpmstest;EndpointSuffix=core.windows.net;"
        + $"AccountKey={Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))}";

    private static IFileStorage Resolve(string environment, string? connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:ConnectionString"] = connectionString })
            .Build();
        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = environment })
            .AddSingleton(TimeProvider.System)
            .AddFileStorage()
            .BuildServiceProvider()
            .GetRequiredService<IFileStorage>();
    }

    [Fact]
    public void A_connection_string_selects_azure_and_production_requires_one()
    {
        Assert.IsType<AzureBlobFileStorage>(Resolve(Environments.Production, ConnectionString));
        Assert.IsType<LocalFileStorage>(Resolve(Environments.Development, null));
        Assert.IsType<LocalFileStorage>(Resolve(Environments.Development, ""));
        Assert.Throws<InvalidOperationException>(() => Resolve(Environments.Production, null));
    }

    [Fact]
    public void The_azure_link_only_reads_one_blob_until_it_expires()
    {
        var storage = Resolve(Environments.Production, ConnectionString);
        var expiresAt = new DateTimeOffset(2027, 3, 1, 8, 10, 0, TimeSpan.Zero);

        var link = storage.CreateReadLink("projects/7/abc.pdf", "Final report.pdf", expiresAt);

        var query = HttpUtility.ParseQueryString(link.Query);
        Assert.Equal("https://rpmstest.blob.core.windows.net/deliverables/projects/7/abc.pdf",
            link.GetLeftPart(UriPartial.Path));
        Assert.Equal(("r", "b", "2027-03-01T08:10:00Z"), (query["sp"], query["sr"], query["se"]));
        Assert.Equal("attachment; filename*=UTF-8''Final%20report.pdf", query["rscd"]);
        Assert.False(string.IsNullOrEmpty(query["sig"]));
    }
}
