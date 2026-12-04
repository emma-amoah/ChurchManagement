using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Tenancy;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ChurchManagement.Tests;

// A real Postgres, because the things worth testing (query filters, foreign keys, unique indexes, the migrations themselves)
// behave differently in fake in-memory databases.
//
// Set TEST_PGSQL_CONNECTION to a connection string of a server where a database can be created (CI does this with a Postgres
// container). Without it the tests are reported as skipped, not passed.
//   PowerShell:  $env:TEST_PGSQL_CONNECTION = "Host=localhost;Port=5432;Username=postgres;Password=<your local password>"
public sealed class PostgresFixture : IAsyncLifetime
{
    private string? _serverConnection;
    private string? _databaseConnection;
    private string? _databaseName;

    public bool Available => _databaseConnection is not null;

    public Guid ChurchA { get; private set; }
    public Guid ChurchB { get; private set; }

    public async Task InitializeAsync()
    {
        _serverConnection = Environment.GetEnvironmentVariable("TEST_PGSQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(_serverConnection)) return;

        await WaitForServerAsync(_serverConnection);

        // Lowercase, Postgres folds unquoted identifiers to lowercase; quoting isn't needed for a name this simple
        // but an all-lowercase name avoids ever having to think about it.
        _databaseName = $"overseer_test_{Guid.NewGuid():N}".ToLowerInvariant();
        await using (var connection = new NpgsqlConnection(_serverConnection))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{_databaseName}\"";
            await command.ExecuteNonQueryAsync();
        }

        _databaseConnection = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _databaseName }.ConnectionString;

        // The real migrations, in order: if one is broken this fails here, which is the point
        await using (var db = Db(null)) await db.Database.MigrateAsync();

        await using var seed = Db(null);
        var plan = new Plan { Code = "test", Name = "Test" };
        var a = new Tenant { Name = "Grace Chapel", Code = "grace", Plan = plan };
        var b = new Tenant { Name = "Hope Assembly", Code = "hope", Plan = plan };
        seed.Tenants.AddRange(a, b);
        await seed.SaveChangesAsync();
        ChurchA = a.Id;
        ChurchB = b.Id;
    }

    // A context working for one church (or for none, like start-up and platform work)
    public AppDbContext Db(Guid? church)
    {
        if (_databaseConnection is null) throw new InvalidOperationException("No test database.");
        var tenant = new TenantContext();
        if (church is { } id) tenant.Use(id);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_databaseConnection).Options;
        return new AppDbContext(options, new NobodySignedIn(), tenant, TimeProvider.System);
    }

    public async Task DisposeAsync()
    {
        if (_serverConnection is null || _databaseName is null) return;
        try
        {
            NpgsqlConnection.ClearAllPools();
            await using var connection = new NpgsqlConnection(_serverConnection);
            await connection.OpenAsync();
            await using (var kill = connection.CreateCommand())
            {
                // Postgres refuses to drop a database with other open connections; force them closed first.
                kill.CommandText =
                    "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid()";
                kill.Parameters.AddWithValue("name", _databaseName);
                await kill.ExecuteNonQueryAsync();
            }
            await using var drop = connection.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS \"{_databaseName}\"";
            await drop.ExecuteNonQueryAsync();
        }
        catch
        {
            // a leftover test database is harmless
        }
    }

    // The container needs a while to start
    private static async Task WaitForServerAsync(string connectionString)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 45; attempt++)
        {
            try
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                return;
            }
            catch (Exception ex)
            {
                last = ex;
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
        throw new InvalidOperationException("The test Postgres server did not become available.", last);
    }

    private sealed class NobodySignedIn : ICurrentUser
    {
        public Guid? UserId => null;
        public string? IpAddress => null;
        public bool IsInRole(string role) => false;
    }
}
