namespace Rpms.Application.Common;

/// <summary>Questions about login accounts that services need without referencing ASP.NET Core Identity.</summary>
public interface IUserDirectory
{
    /// <summary>The subset of <paramref name="userIds"/> that exist and hold <paramref name="role"/>.</summary>
    Task<IReadOnlySet<int>> GetUserIdsInRoleAsync(IReadOnlyCollection<int> userIds, string role, CancellationToken ct);

    /// <summary>Ids of the accounts holding <paramref name="role"/>, as a query that runs in SQL with the caller's.</summary>
    IQueryable<int> UserIdsInRole(string role);

    /// <summary>Sign-in email of each of the <paramref name="userIds"/> that exists.</summary>
    Task<IReadOnlyDictionary<int, string>> GetEmailsAsync(IReadOnlyCollection<int> userIds, CancellationToken ct);
}
