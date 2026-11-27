using Microsoft.AspNetCore.Identity;

namespace Sage.Api;

// M1A ONLY: one process-local Identity user. Identity owns hashing and verification.
public sealed class TestOwnerStore : IUserPasswordStore<IdentityUser>, IUserSecurityStampStore<IdentityUser>
{
    private IdentityUser? owner;
    public Task<IdentityResult> CreateAsync(IdentityUser user, CancellationToken ct) { owner = user; return Task.FromResult(IdentityResult.Success); }
    public Task<IdentityResult> UpdateAsync(IdentityUser user, CancellationToken ct) => Task.FromResult(IdentityResult.Success);
    public Task<IdentityResult> DeleteAsync(IdentityUser user, CancellationToken ct) { owner = null; return Task.FromResult(IdentityResult.Success); }
    public Task<IdentityUser?> FindByIdAsync(string id, CancellationToken ct) => Task.FromResult(owner?.Id == id ? owner : null);
    public Task<IdentityUser?> FindByNameAsync(string name, CancellationToken ct) => Task.FromResult(owner?.NormalizedUserName == name ? owner : null);
    public Task<string> GetUserIdAsync(IdentityUser user, CancellationToken ct) => Task.FromResult(user.Id);
    public Task<string?> GetUserNameAsync(IdentityUser user, CancellationToken ct) => Task.FromResult(user.UserName);
    public Task SetUserNameAsync(IdentityUser user, string? name, CancellationToken ct) { user.UserName = name; return Task.CompletedTask; }
    public Task<string?> GetNormalizedUserNameAsync(IdentityUser user, CancellationToken ct) => Task.FromResult(user.NormalizedUserName);
    public Task SetNormalizedUserNameAsync(IdentityUser user, string? name, CancellationToken ct) { user.NormalizedUserName = name; return Task.CompletedTask; }
    public Task SetPasswordHashAsync(IdentityUser user, string? hash, CancellationToken ct) { user.PasswordHash = hash; return Task.CompletedTask; }
    public Task<string?> GetPasswordHashAsync(IdentityUser user, CancellationToken ct) => Task.FromResult(user.PasswordHash);
    public Task<bool> HasPasswordAsync(IdentityUser user, CancellationToken ct) => Task.FromResult(user.PasswordHash != null);
    public Task SetSecurityStampAsync(IdentityUser user, string stamp, CancellationToken ct) { user.SecurityStamp = stamp; return Task.CompletedTask; }
    public Task<string?> GetSecurityStampAsync(IdentityUser user, CancellationToken ct) => Task.FromResult(user.SecurityStamp);
    public void Dispose() { }
}
