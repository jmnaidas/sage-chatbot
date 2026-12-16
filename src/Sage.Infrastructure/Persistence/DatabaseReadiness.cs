using Npgsql;
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sage.Persistence.Tests")]
namespace Sage.Infrastructure.Persistence;

public interface IDatabaseReadiness
{
    Task<bool> Ready(CancellationToken cancellation);
}

public sealed class DatabaseReadiness : IDatabaseReadiness
{
    private readonly DatabaseTarget? fixture;
    public DatabaseReadiness() { }
    public DatabaseReadiness(DatabaseTarget target) => fixture = target.EnvironmentName == "test" ? target : throw new InvalidDataException();
    private static readonly SemaphoreSlim Slots = new(8);
    public async Task<bool> Ready(CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            return await Probe(timeout.Token).WaitAsync(timeout.Token);
        }
        catch when (!cancellation.IsCancellationRequested) { return false; }
    }

    private async Task<bool> Probe(CancellationToken ct)
    {
        await Slots.WaitAsync(ct);
        try { return await Check(fixture ?? DatabaseTarget.Load("dev"), ct); }
        finally { Slots.Release(); }
    }

    public static async Task<bool> Check(DatabaseTarget target, CancellationToken ct)
    {
        await using var connection = target.Runtime();
        await connection.OpenAsync(ct);
        await target.VerifyAsync(connection, false, ct);
        await using var query = new NpgsqlCommand("""
            SELECT (SELECT array_agg("MigrationId"::text ORDER BY "MigrationId") = @migration FROM sage_guard.migrations)
             AND (SELECT count(*) = 1 AND bool_and(id = 1 AND revision = 1 AND installation = @id
                 AND token <> '00000000-0000-0000-0000-000000000000' AND isfinite(created_utc)) FROM sage.foundation)
             AND (SELECT string_agg(relname,',' ORDER BY relname COLLATE "C") = @objects
                FROM pg_class WHERE relnamespace='sage'::regnamespace AND relkind <> 'i')
             AND ((NOT EXISTS(SELECT FROM sage."AspNetUsers") AND NOT EXISTS(SELECT FROM sage.workspace))
               OR ((SELECT count(*) FROM sage."AspNetUsers")=1 AND EXISTS(
                  SELECT FROM sage."AspNetUsers" u JOIN sage.workspace w ON w.owner_id=u."Id"
                  JOIN sage.membership m ON (m.workspace_id,m.owner_id)=(w.id,w.owner_id)
                  WHERE u."NormalizedUserName"='OWNER' AND w.kind='personal' AND u."SecurityStamp" IS NOT NULL)))
             AND EXISTS(SELECT FROM pg_extension WHERE extname='vector' AND extversion IN ('0.8.1','0.8.7') AND extnamespace='sage_vector'::regnamespace)
             AND NOT EXISTS(SELECT FROM pg_proc WHERE pronamespace='sage'::regnamespace)
             AND (SELECT count(*) = 5 FROM pg_attribute WHERE attrelid='sage.foundation'::regclass AND attnum > 0 AND NOT attisdropped)
             AND NOT has_table_privilege('sage.foundation','INSERT,UPDATE,DELETE,TRUNCATE')
             AND NOT has_table_privilege('sage_guard.target','INSERT,UPDATE,DELETE,TRUNCATE')
             AND NOT has_table_privilege('sage."__EFMigrationsHistory"','SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
            """, connection);
        query.Parameters.AddWithValue("migration", DatabaseTarget.History);
        query.Parameters.AddWithValue("objects", DatabaseTarget.CurrentObjects);
        query.Parameters.AddWithValue("id", target.Id);
        return await query.ExecuteScalarAsync(ct) is true;
    }
}
