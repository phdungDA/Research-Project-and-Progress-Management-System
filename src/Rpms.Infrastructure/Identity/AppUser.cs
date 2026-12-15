using Microsoft.AspNetCore.Identity;

namespace Rpms.Infrastructure.Identity;

/// <summary>Login account (AspNetUsers, int key). Business profile data lives in Researcher.</summary>
public class AppUser : IdentityUser<int>
{
}

/// <summary>System role (AspNetRoles, int key); names are the constants in Rpms.Domain.Roles.</summary>
public class AppRole : IdentityRole<int>
{
    public AppRole()
    {
    }

    public AppRole(string roleName) : base(roleName)
    {
    }
}
