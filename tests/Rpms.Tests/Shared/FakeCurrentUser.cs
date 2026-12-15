using Rpms.Application.Common;

namespace Rpms.Tests.Shared;

internal sealed class FakeCurrentUser(int userId, params string[] roles) : ICurrentUser
{
    public bool IsAuthenticated => true;

    public int UserId => userId;

    public string? Email => $"user{userId}@rpms.test";

    public IReadOnlyCollection<string> Roles { get; } = roles;

    public bool IsInRole(string role) => Roles.Contains(role);
}
