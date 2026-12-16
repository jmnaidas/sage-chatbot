using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
namespace Sage.Infrastructure.Persistence;

public sealed class Foundation
{
    public int Id { get; init; }
    public Guid Installation { get; init; }
    public int Revision { get; init; }
    public Guid Token { get; init; }
    public DateTime CreatedUtc { get; init; }
}

public sealed class SageDbContext(DbContextOptions<SageDbContext> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Foundation> Foundation => Set<Foundation>();
    public IQueryable<Workspace> Authorized(string owner) =>
        Set<Workspace>().Where(w=>w.Owner==owner && Set<Membership>().Any(m=>m.Owner==owner && m.Workspace==w.Id));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("sage");
        base.OnModelCreating(model);
        var workspace = model.Entity<Workspace>();
        workspace.ToTable("workspace", t => t.HasCheckConstraint("workspace_kind", "kind IN ('personal','eval','portfolio')"));
        workspace.HasKey(x=>x.Id);
        workspace.Property(x=>x.Id).HasColumnName("id");
        workspace.Property(x=>x.Owner).HasColumnName("owner_id");
        workspace.Property(x=>x.Kind).HasColumnName("kind");
        workspace.HasOne<IdentityUser>().WithMany().HasForeignKey(x=>x.Owner).OnDelete(DeleteBehavior.Restrict);
        workspace.HasIndex(x=>new{x.Owner,x.Kind}).IsUnique();
        workspace.HasAlternateKey(x=>new{x.Id,x.Owner});
        var member = model.Entity<Membership>();
        member.ToTable("membership");
        member.HasKey(x=>new{x.Workspace,x.Owner});
        member.Property(x=>x.Workspace).HasColumnName("workspace_id");
        member.Property(x=>x.Owner).HasColumnName("owner_id");
        member.HasOne<Workspace>().WithMany().HasForeignKey(x=>new{x.Workspace,x.Owner}).HasPrincipalKey(x=>new{x.Id,x.Owner}).OnDelete(DeleteBehavior.Restrict);
        var row = model.Entity<Foundation>();
        row.ToTable("foundation", "sage", t => t.HasCheckConstraint("singleton", "id = 1 AND revision = 1"));
        row.Property(f => f.Id).HasColumnName("id").ValueGeneratedNever();
        row.Property(f => f.Installation).HasColumnName("installation");
        row.Property(f => f.Revision).HasColumnName("revision");
        row.Property(f => f.Token).HasColumnName("token").HasDefaultValueSql("gen_random_uuid()");
        row.Property(f => f.CreatedUtc).HasColumnName("created_utc").HasDefaultValueSql("CURRENT_TIMESTAMP");
    }
}

// Offline design only. No connection string or credentials.
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<SageDbContext>
{
    public SageDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<SageDbContext>()
        .UseNpgsql(o => o.MigrationsHistoryTable("__EFMigrationsHistory", "sage")).Options);
}
public sealed record Workspace(Guid Id, string Owner, string Kind);
public sealed record Membership(Guid Workspace, string Owner);
