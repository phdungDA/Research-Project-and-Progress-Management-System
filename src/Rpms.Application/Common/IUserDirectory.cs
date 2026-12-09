namespace Rpms.Application.Common;

/// <summary>Questions about login accounts that services need without referencing ASP.NET Core Identity.</summary>
public interface IUserDirectory
{
    /// <summary>The subset of <paramref name="userIds"/> that exist and hold <paramref name="role"/>.</summary>
    Task<IReadOnlySet<int>> GetUserIdsInRoleAsync(IReadOnlyCollection<int> userIds, string role, CancellationToken ct);
}
