using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Sage.Infrastructure.Persistence;

var stage = "target";
try
{
    if (args is [var ownerTarget, "--owner-count"])
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var database = DatabaseTarget.Load(ownerTarget);
        if (!await DatabaseReadiness.Check(database, deadline.Token)) return 1;
        await using var ownerConnection = database.Runtime();
        await ownerConnection.OpenAsync(deadline.Token);
        await database.VerifyAsync(ownerConnection, false, deadline.Token);
        await using var count = new NpgsqlCommand("""SELECT count(*) FROM sage."AspNetUsers" """, ownerConnection);
        Console.WriteLine(await count.ExecuteScalarAsync(deadline.Token));
        return 0;
    }
    if (args is [var name, "--probe"])
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        return await DatabaseReadiness.Check(DatabaseTarget.Load(name), timeout.Token) ? 0 : 1;
    }
    if (args is [var profile, "--provision", var installation])
    {
        var selected=DatabaseTarget.Load(profile);
        if(selected.Id!=Guid.Parse(installation)) return 1;
        return await OwnerSetup.Run(selected);
    }
    if (args.Length != 3 || args[1] != "--execute") throw new InvalidDataException();
    var target = DatabaseTarget.Load(args[0]);
    if (target.Id != Guid.Parse(args[2])) throw new InvalidDataException();
    stage = "login";
    await using var connection = target.Connect("sage_migrator" + target.Suffix, Console.ReadLine()!);
    await connection.OpenAsync();
    await using var transaction = await connection.BeginTransactionAsync();
    async Task<object?> Scalar(string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        return await command.ExecuteScalarAsync();
    }

    stage = "identity";
    await target.VerifyAsync(connection, true, default);
    if (await Scalar("SELECT pg_try_advisory_xact_lock(17683101)") is not true) throw new InvalidDataException();

    stage = "inventory";
    const string inventory = """
        SELECT coalesce(string_agg(c.relname, ',' ORDER BY c.relname COLLATE "C"),'')
        FROM pg_class c JOIN pg_namespace n ON c.relnamespace=n.oid
        WHERE n.nspname='sage' AND c.relkind <> 'i'
        """;
    const string installed = DatabaseTarget.CurrentObjects;
    var before = (string?)await Scalar(inventory);
    if (before is not ("" or DatabaseTarget.FoundationObjects or DatabaseTarget.IdentityObjects or DatabaseTarget.ConversationObjects or DatabaseTarget.RecoveryObjects or installed) || await Scalar("""
        SELECT EXISTS(SELECT FROM pg_proc WHERE pronamespace='sage'::regnamespace)
          OR EXISTS(SELECT FROM pg_type WHERE typnamespace='sage'::regnamespace AND typrelid=0 AND typelem=0)
          OR EXISTS(SELECT FROM pg_trigger WHERE NOT tgisinternal AND tgrelid IN
                    (SELECT oid FROM pg_class WHERE relnamespace='sage'::regnamespace))
        """) is not false) throw new InvalidDataException();

    if (before != "" && await Scalar("""
        SELECT count(*) = 5 AND bool_and(attnotnull) FROM pg_attribute
        WHERE attrelid='sage.foundation'::regclass AND attnum > 0 AND NOT attisdropped
        """) is not true) throw new InvalidDataException();
    stage = "review";
    var options = new DbContextOptionsBuilder<SageDbContext>()
        .UseNpgsql(connection, p => p.MigrationsHistoryTable("__EFMigrationsHistory", "sage")).Options;
    await using var context = new SageDbContext(options);
    await context.Database.UseTransactionAsync(transaction);
    if (!context.Database.GetMigrations().SequenceEqual(DatabaseTarget.History) ||
        context.Database.HasPendingModelChanges()) throw new InvalidDataException();
    var index = before switch { "" => 0, DatabaseTarget.FoundationObjects => 1, DatabaseTarget.IdentityObjects => 2, DatabaseTarget.ConversationObjects => 3, DatabaseTarget.RecoveryObjects => 4, _ => DatabaseTarget.History.Length };
    if (index > 0 && (!(await context.Database.GetAppliedMigrationsAsync()).SequenceEqual(DatabaseTarget.History.Take(index)) ||
        await Scalar("""SELECT bool_and("ProductVersion"=CASE WHEN "MigrationId"='20261216150000_LibraryV5' THEN '10.0.16' ELSE '10.0.12' END) FROM sage."__EFMigrationsHistory" """) is not true))
        throw new InvalidDataException();
    for (int i = index; i < DatabaseTarget.History.Length; i++)
    {
        var migrationName = DatabaseTarget.History[i].Split('_')[1];
        using var file = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream(migrationName+".sql")!);
        var sql = context.GetService<IMigrator>().GenerateScript(i == 0 ? null : DatabaseTarget.History[i-1],
            DatabaseTarget.History[i],MigrationsSqlGenerationOptions.NoTransactions);
        if(i<4)sql=sql.Replace($"VALUES ('{DatabaseTarget.History[i]}', '10.0.16');",$"VALUES ('{DatabaseTarget.History[i]}', '10.0.12');");
        if (sql.ReplaceLineEndings().Trim() != file.ReadToEnd().ReplaceLineEndings().Trim()) throw new InvalidDataException();
        stage = "apply";
        await Scalar(sql);
    }
    stage = "verify";
    if ((string?)await Scalar(inventory) != installed ||
        !(await context.Database.GetAppliedMigrationsAsync()).SequenceEqual(DatabaseTarget.History) ||
        (await context.Database.GetPendingMigrationsAsync()).Any() ||
        await Scalar("""SELECT "ProductVersion" FROM sage."__EFMigrationsHistory" ORDER BY "MigrationId" DESC LIMIT 1 """) as string != "10.0.16")
        throw new InvalidDataException();
    var row = await context.Foundation.AsNoTracking().SingleAsync();
    if (row.Installation != target.Id || row.Id != 1 || row.Revision != 1 || row.Token == Guid.Empty ||
        row.CreatedUtc.Kind != DateTimeKind.Utc) throw new InvalidDataException();
    await transaction.CommitAsync();
    Console.WriteLine(index == 0 ? "Applied" : index < DatabaseTarget.History.Length ? "Upgraded" : "Unchanged");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Foundation rejected at {stage} ({(error as PostgresException)?.SqlState ?? error.GetBaseException().GetType().Name}).");
    return 1;
}
