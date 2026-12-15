using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rpms.Application.Deliverables;

namespace Rpms.Infrastructure.Storage;

public static class FileStorageRegistration
{
    /// <summary>
    /// Azure Blob Storage when <c>Storage:ConnectionString</c> is set (User Secrets or App Settings, never in a
    /// file of the repository); otherwise the local folder <c>Storage:LocalPath</c>, outside Production only.
    /// </summary>
    public static IServiceCollection AddFileStorage(this IServiceCollection services) =>
        services.AddSingleton<IFileStorage>(provider =>
        {
            var section = provider.GetRequiredService<IConfiguration>().GetSection("Storage");
            if (section["ConnectionString"] is { Length: > 0 } connectionString)
            {
                var container = section["Container"] is { Length: > 0 } name ? name : "deliverables";
                return new AzureBlobFileStorage(connectionString, container);
            }

            if (provider.GetRequiredService<IHostEnvironment>().IsProduction())
            {
                throw new InvalidOperationException(
                    "Storage:ConnectionString is not configured. Production keeps deliverable files in Azure Blob Storage.");
            }

            var path = section["LocalPath"] is { Length: > 0 } local
                ? local
                : Path.Combine(Path.GetTempPath(), "rpms-files");
            return new LocalFileStorage(path, provider.GetRequiredService<TimeProvider>());
        });
}
