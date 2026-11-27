using Microsoft.AspNetCore.Identity;

namespace Sage.Api;

public static class OwnerProvisioning
{
    public static Task<IdentityResult> CreateAsync(UserManager<IdentityUser> users, string? password)
    {
        if (string.IsNullOrEmpty(password)) return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordMissing", Description = "Provide an owner password. It must contain at least 12 characters, uppercase, lowercase, a digit and a symbol." }));
        if (password.Length > 256) return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordTooLong", Description = "Use at most 256 characters so the owner can sign in." }));
        return users.CreateAsync(new IdentityUser("owner"), password);
    }
}
