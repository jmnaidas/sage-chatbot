using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sage.Infrastructure.Persistence;

internal static class OwnerSetup
{
    public static async Task<int> Run(DatabaseTarget target)
    {
        if (!await DatabaseReadiness.Check(target,default)) return 1;
        await using var connection = target.Connect("sage_migrator"+target.Suffix, Console.ReadLine()!);
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<SageDbContext>(o=>o.UseNpgsql(connection));
        services.AddIdentityCore<IdentityUser>(o=>o.Password.RequiredLength=12).AddEntityFrameworkStores<SageDbContext>();
        await using var provider=services.BuildServiceProvider();
        await using var scope=provider.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<SageDbContext>();
        await using var tx=await db.Database.BeginTransactionAsync();
        await target.VerifyAsync(connection,true,default);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(17683101)");
        if(await db.Users.AnyAsync() || await db.Set<Workspace>().AnyAsync()) return 3;
        var password=Console.ReadLine();
        if(password is null || password.Length is <12 or >256) return 2;
        var user=new IdentityUser("owner");
        var manager=scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        if(!(await manager.CreateAsync(user,password)).Succeeded) return 2;
        var space=new Workspace(Guid.NewGuid(),user.Id,"personal");
        db.Add(space);
        db.Add(new Membership(space.Id,user.Id));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return 0;
    }
}
