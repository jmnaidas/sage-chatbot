using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace Sage.Infrastructure.Persistence;

public sealed record DatabaseTarget(string Target, Guid Id, int Port)
{
    public const string Migration = "20261214181821_FoundationV1";
    public static readonly string[] History = [Migration, "20261215200601_OwnerV2","20261215201220_ConversationV3","20261215201740_RecoveryV4","20261216150000_LibraryV5"];
    public const string FoundationObjects = "__EFMigrationsHistory,foundation";
    public const string IdentityObjects = "AspNetRoleClaims,AspNetRoleClaims_Id_seq,AspNetRoles,AspNetUserClaims,AspNetUserClaims_Id_seq,AspNetUserLogins,AspNetUserRoles,AspNetUserTokens,AspNetUsers,__EFMigrationsHistory,foundation,membership,workspace";
    public const string ConversationObjects = "AspNetRoleClaims,AspNetRoleClaims_Id_seq,AspNetRoles,AspNetUserClaims,AspNetUserClaims_Id_seq,AspNetUserLogins,AspNetUserRoles,AspNetUserTokens,AspNetUsers,__EFMigrationsHistory,attempt,citation,conversation,foundation,membership,message,receipt,workspace";
    public const string RecoveryObjects = "AspNetRoleClaims,AspNetRoleClaims_Id_seq,AspNetRoles,AspNetUserClaims,AspNetUserClaims_Id_seq,AspNetUserLogins,AspNetUserRoles,AspNetUserTokens,AspNetUsers,__EFMigrationsHistory,attempt,citation,conversation,deletion,foundation,membership,message,operation,processing_attempt,receipt,workspace,writer";
    public const string CurrentObjects = "AspNetRoleClaims,AspNetRoleClaims_Id_seq,AspNetRoles,AspNetUserClaims,AspNetUserClaims_Id_seq,AspNetUserLogins,AspNetUserRoles,AspNetUserTokens,AspNetUsers,__EFMigrationsHistory,attempt,build,citation,conversation,deletion,document,edition,foundation,library,membership,message,operation,passage,personalization,processing_attempt,receipt,topic,workspace,writer";
    public string Database => "sage_" + Target;
    public string EnvironmentName => Target == "dev" ? "dev" : "test";
    public string Suffix => Target == "dev" ? "" : "_" + Target;
    public static string Folder(string target)
    {
        if (!Regex.IsMatch(target, @"\A(dev|test[a-f0-9]{12})\z")) throw new InvalidDataException();
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sage", "M1CA", target);
    }
    public static DatabaseTarget Load(string expected)
    {
        var path = Path.Combine(Folder(expected), "target.json");
        var value = JsonSerializer.Deserialize<DatabaseTarget>(File.ReadAllBytes(path))!;
        if (value.Target != expected) throw new InvalidDataException();
        value.Validate();
        return value;
    }

    private void Validate()
    {
        _ = Folder(Target);
        if (Id == Guid.Empty || Port is < 1024 or > 65535 || (Target == "dev") != (Port == 55432))
            throw new InvalidDataException();
    }

    public NpgsqlConnection Connect(string role, string password)
    {
        Validate();
        if (role != "sage_runtime" + Suffix && role != "sage_migrator" + Suffix) throw new InvalidDataException();
        var options = new NpgsqlConnectionStringBuilder {
            Host = "127.0.0.1", Port = Port, Username = role, Database = Database, Password = password,
            SearchPath = "pg_catalog", Timezone = "UTC", SslMode = SslMode.VerifyFull,
            RootCertificate = Path.Combine(Folder(Target), "ca.pem"), Timeout = 2, CommandTimeout = 2,
            Pooling = false, IncludeErrorDetail = false, LogParameters = false, PersistSecurityInfo = false
        };
        return new(options.ConnectionString);
    }

    public NpgsqlConnection Runtime() => Connect("sage_runtime" + Suffix, RuntimePassword());

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public IntPtr Bytes; }
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob data, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out Blob result);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr p);

    private string RuntimePassword()
    {
        byte[] encrypted = File.ReadAllBytes(Path.Combine(Folder(Target), "runtime.bin"));
        var pin = GCHandle.Alloc(encrypted, GCHandleType.Pinned);
        try
        {
            var blob = new Blob { Size = encrypted.Length, Bytes = pin.AddrOfPinnedObject() };
            if (!CryptUnprotectData(ref blob, 0, 0, 0, 0, 1, out var clear)) throw new CryptographicException();
            try { return Marshal.PtrToStringUTF8(clear.Bytes, clear.Size)!; }
            finally { Marshal.Copy(new byte[clear.Size], 0, clear.Bytes, clear.Size); LocalFree(clear.Bytes); }
        }
        finally { pin.Free(); }
    }

    public async Task VerifyAsync(NpgsqlConnection connection, bool migration, CancellationToken ct)
    {
        await using var check = new NpgsqlCommand("""
            SELECT current_database() = @db AND current_user = @role AND session_user = current_user
                AND current_setting('server_version_num')::int BETWEEN 170000 AND 179999
                AND (SELECT ssl FROM pg_stat_ssl WHERE pid = pg_backend_pid())
                AND (SELECT count(*) = 1 AND bool_and(installation = @id AND db = @db AND environment = @env)
                     FROM sage_guard.target)
                AND NOT (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls)
                AND NOT has_database_privilege(current_database(), 'CREATE,TEMP')
                AND NOT has_schema_privilege('sage_guard','CREATE')
                AND has_schema_privilege('sage','CREATE') = @ddl
            FROM pg_roles WHERE rolname = current_user
            """, connection);
        check.Parameters.AddWithValue("db", Database);
        check.Parameters.AddWithValue("role", (migration ? "sage_migrator" : "sage_runtime") + Suffix);
        check.Parameters.AddWithValue("id", Id);
        check.Parameters.AddWithValue("env", EnvironmentName);
        check.Parameters.AddWithValue("ddl", migration);
        if (await check.ExecuteScalarAsync(ct) is not true) throw new InvalidDataException();
    }
}
