using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Sage.Api;

internal static class LegacyHost
{
    public static void Seed(this IServiceCollection services,string password)
    {
        var owner=new IdentityUser("owner"){NormalizedUserName="OWNER",SecurityStamp=Guid.NewGuid().ToString()};
        owner.PasswordHash=new PasswordHasher<IdentityUser>().HashPassword(owner,password);
        var store=new TestOwnerStore();
        store.CreateAsync(owner,default).GetAwaiter().GetResult();
        services.AddSingleton<IStreamJournal,MemoryJournal>();
        services.AddSingleton<IUserStore<IdentityUser>>(store);
    }
}
