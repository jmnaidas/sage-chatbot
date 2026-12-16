using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using Sage.Infrastructure.Persistence;
using Xunit;

public sealed class PostgresFixture
{
    public DatabaseTarget Target { get; }
    public PostgresFixture()
    {
        var name = Environment.GetEnvironmentVariable("SAGE_TEST_TARGET");
        if (name is null || !name.StartsWith("test", StringComparison.Ordinal)) throw new InvalidOperationException("Disposable test target required");
        Target = DatabaseTarget.Load(name);
    }
    public async Task<NpgsqlConnection> Open(bool migration = false)
    {
        var c = migration ? Target.Connect("sage_migrator" + Target.Suffix,
            Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(
                Path.Combine(DatabaseTarget.Folder(Target.Target), "migrator.bin")), null, DataProtectionScope.CurrentUser))) : Target.Runtime();
        await c.OpenAsync();
        await Target.VerifyAsync(c, migration, default);
        return c;
    }
}

public sealed class FoundationTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task RuntimeCanReadButCannotMutateOrEscalate()
    {
        await using var c = await fixture.Open();
        await using var read = new NpgsqlCommand("SELECT token FROM sage.foundation", c);
        Assert.IsType<Guid>(await read.ExecuteScalarAsync());
        foreach (var sql in new[] {
            "CREATE TABLE sage.denied(id int)", "CREATE TEMP TABLE denied(id int)",
            "UPDATE sage_guard.target SET db=db", "UPDATE sage.foundation SET revision=revision",
            "SELECT * FROM sage.\"__EFMigrationsHistory\"", "SET ROLE sage_migrator" + fixture.Target.Suffix,
            "ALTER ROLE sage_runtime" + fixture.Target.Suffix + " SUPERUSER" })
        {
            await using var tx = await c.BeginTransactionAsync();
            await using var cmd = new NpgsqlCommand(sql, c, tx);
            var error = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal("42501", error.SqlState);
            await tx.RollbackAsync();
        }
    }

    [Fact]
    public async Task GuardIsImmutableAndFailedTransactionLeavesNoObjects()
    {
        await using var c = await fixture.Open(true);
        await using var tx = await c.BeginTransactionAsync();
        await using var fault = new NpgsqlCommand("CREATE TABLE sage.rollback_probe(id int); UPDATE sage_guard.target SET db=db",c,tx);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => fault.ExecuteNonQueryAsync());
        Assert.Equal("42501", denied.SqlState);
        await tx.RollbackAsync();
        await using var check = new NpgsqlCommand("SELECT to_regclass('sage.rollback_probe') IS NULL",c);
        Assert.True((bool)(await check.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task WrongMarkerRejected()
    {
        await using var c = await fixture.Open();
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            (fixture.Target with {Id = Guid.NewGuid()}).VerifyAsync(c, false, default));
    }

    [Fact]
    public async Task BadPasswordIsRejectedWithoutDisclosure()
    {
        var target = fixture.Target;
        var canary = Guid.NewGuid().ToString("N");
        await using var c = target.Connect("sage_runtime" + target.Suffix, canary);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => c.OpenAsync());
        Assert.Equal("28P01", failure.SqlState);
        Assert.DoesNotContain(canary, failure.ToString());
    }

    [Fact]
    public async Task MaintenanceAccessDenied()
    {
        await using var c = fixture.Target.Runtime();
        c.ConnectionString = new NpgsqlConnectionStringBuilder(c.ConnectionString) { Database="postgres" }.ConnectionString;
        var failure = await Assert.ThrowsAsync<PostgresException>(() => c.OpenAsync());
        Assert.Equal("28000", failure.SqlState);
    }

    [Fact]
    public async Task WrongTrustRootRejected()
    {
        await using var c = fixture.Target.Runtime();
        var path = Path.GetTempFileName();
        try
        {
            using var rsa = RSA.Create(2048);
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest(
                "CN=Unrelated",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow.AddHours(1));
            File.WriteAllText(path, cert.ExportCertificatePem());
            c.ConnectionString = new NpgsqlConnectionStringBuilder(c.ConnectionString) { RootCertificate=path }.ConnectionString;
            var error = await Assert.ThrowsAsync<NpgsqlException>(() => c.OpenAsync());
            Assert.IsType<System.Security.Authentication.AuthenticationException>(error.GetBaseException());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ExactHistoryAndSentinelAreReady()
    {
        Assert.True(await DatabaseReadiness.Check(fixture.Target,default));
    }
    [Fact]
    public async Task TrustedCertificateWithWrongIdentityFails()
    {
        using var tcp = new System.Net.Sockets.TcpClient();
        await tcp.ConnectAsync("127.0.0.1",fixture.Target.Port);
        using var transport = tcp.GetStream();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await transport.WriteAsync(new byte[]{0,0,0,8,4,210,22,47}, timeout.Token);
        var response = new byte[1];
        await transport.ReadExactlyAsync(response,timeout.Token);
        Assert.Equal((byte)'S',response[0]);
        using var tls = new System.Net.Security.SslStream(transport);
        using var ca = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(
            File.ReadAllText(Path.Combine(DatabaseTarget.Folder(fixture.Target.Target),"ca.pem")));
        var options = new System.Net.Security.SslClientAuthenticationOptions {
            TargetHost = "wrong.invalid",
            CertificateChainPolicy = new() {
                TrustMode = System.Security.Cryptography.X509Certificates.X509ChainTrustMode.CustomRootTrust,
                RevocationMode = System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck,
                CustomTrustStore = { ca }
            }
        };
        var failure = await Assert.ThrowsAsync<System.Security.Authentication.AuthenticationException>(
            () => tls.AuthenticateAsClientAsync(options,timeout.Token));
        Assert.Contains("NameMismatch",failure.Message);
    }
    [Fact]
    public void RejectCrossEnvironmentAndRemoteConfigurationBeforeConnect()
    {
        var target = fixture.Target;
        foreach (var bad in new[] { target with {Port=55432}, target with {Target="dev"},
                    target with {Target="remote.example"}, target with {Id=Guid.Empty} })
            Assert.Throws<InvalidDataException>(() => bad.Connect("sage_runtime"+bad.Suffix,"invalid"));
        using var runtime = target.Runtime();
        var settings = new NpgsqlConnectionStringBuilder(runtime.ConnectionString);
        Assert.True(settings.Host == "127.0.0.1" && settings.SslMode == SslMode.VerifyFull &&
            settings.Username == "sage_runtime"+target.Suffix && settings.Database == target.Database);
    }
    [Fact]
    public async Task ForeignMembershipNeverAuthorizesTheOtherOwner()
    {
        await using var c=await fixture.Open(true);
        await using var db=new SageDbContext(new DbContextOptionsBuilder<SageDbContext>().UseNpgsql(c).Options);
        await using var tx=await db.Database.BeginTransactionAsync();
        var first=await db.Users.SingleAsync();
        var other=new Microsoft.AspNetCore.Identity.IdentityUser("synthetic");
        var eval=new Workspace(Guid.NewGuid(),other.Id,"eval");
        var portfolio=new Workspace(Guid.NewGuid(),other.Id,"portfolio");
        db.AddRange(other,eval,portfolio,new Membership(eval.Id,other.Id),new Membership(portfolio.Id,other.Id));
        await db.SaveChangesAsync();
        var personal=await db.Authorized(first.Id).SingleAsync();
        Assert.Equal("personal",personal.Kind);
        Assert.False(await db.Authorized(first.Id).AnyAsync(w=>w.Id==eval.Id || w.Id==portfolio.Id));
        Assert.False(await db.Authorized(other.Id).AnyAsync(w=>w.Id==personal.Id));
        Assert.Equal(2,await db.Authorized(other.Id).CountAsync());
        db.Add(new Membership(personal.Id,other.Id));
        await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());
        await tx.RollbackAsync();
    }
}
