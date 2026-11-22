using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ChurchManagement.Tests;

// A real SQL Server, because the things worth testing (query filters, foreign keys, unique indexes, the migrations themselves)
// behave differently in fake in-memory databases.
//
// Set TEST_SQL_CONNECTION to a connection string of a server where a database can be created (CI does this with a SQL Server container).
// Without it the tests are reported as skipped, not passed.
//   PowerShell:  $env:TEST_SQL_CONNECTION = "Server=localhost,1433;User Id=sa;Password=<your local sa password>;TrustServerCertificate=True"
public sealed class SqlServerFixture : IAsyncLifetime
{
    private string? _serverConnection;
    private string? _databaseConnection;
    private string? _databaseName;

    public bool Available => _databaseConnection is not null;

    public Guid ChurchA { get; private set; }
    public Guid ChurchB { get; private set; }

    public async Task InitializeAsync()
    {
        _serverConnection = Environment.GetEnvironmentVariable("TEST_SQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(_serverConnection)) return;

        await WaitForServerAsync(_serverConnection);

        _databaseName = $"overseer_test_{Guid.NewGuid():N}";
        await using (var connection = new SqlConnection(_serverConnection))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{_databaseName}]";
            await command.ExecuteNonQueryAsync();
        }

        _databaseConnection = new SqlConnectionStringBuilder(_serverConnection) { InitialCatalog = _databaseName }.ConnectionString;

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
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_databaseConnection).Options;
        return new AppDbContext(options, new NobodySignedIn(), tenant, TimeProvider.System);
    }

    public async Task DisposeAsync()
    {
        if (_serverConnection is null || _databaseName is null) return;
        try
        {
            SqlConnection.ClearAllPools();
            await using var connection = new SqlConnection(_serverConnection);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]";
            await command.ExecuteNonQueryAsync();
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
                await using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync();
                return;
            }
            catch (Exception ex)
            {
                last = ex;
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
        throw new InvalidOperationException("The test SQL Server did not become available.", last);
    }

    private sealed class NobodySignedIn : ICurrentUser
    {
        public Guid? UserId => null;
        public string? IpAddress => null;
        public bool IsInRole(string role) => false;
    }
}
