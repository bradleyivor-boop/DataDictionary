using DataDictionary.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Respawn;

namespace DataDictionary.Integration.Tests;

/// <summary>
/// One uniquely named LocalDB database per test run: created with the project collation, migrations applied,
/// dropped at the end. <see cref="ResetAsync"/> empties all tables between tests (AC-P0-05, ADR-0002).
/// </summary>
public sealed class LocalDbFixture : IAsyncLifetime
{
    private readonly string _databaseName = $"DataDictionary_Test_{Guid.NewGuid():N}";

    public string ConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={_databaseName};Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=30";

    public DataDictionaryDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<DataDictionaryDbContext>().UseSqlServer(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        await using (var master = new SqlConnection(LocalDbSmokeTests.MasterConnection))
        {
            await master.OpenAsync();
            // The name is a generated GUID, never user input.
#pragma warning disable CA2100
            await using var create = new SqlCommand(
                $"CREATE DATABASE [{_databaseName}] COLLATE {DataDictionaryDbContext.Collation}", master);
#pragma warning restore CA2100
            await create.ExecuteNonQueryAsync();
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

    }

    /// <summary>
    /// Deletes all rows from every table except the EF migrations history. The Respawner is rebuilt on each call
    /// because Respawn refuses to build when the schema has no resettable table (true until the first entity exists)
    /// and tables can be added by tests; a database with nothing to reset is left alone.
    /// </summary>
    public async Task ResetAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();

        await using var count = new SqlCommand(
            "SELECT COUNT(*) FROM sys.tables WHERE name <> '__EFMigrationsHistory'", connection);
        if ((int)(await count.ExecuteScalarAsync())! == 0)
        {
            return;
        }

        var respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = [new Respawn.Graph.Table("__EFMigrationsHistory")]
        });
        await respawner.ResetAsync(connection);
    }

    public async Task DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await using var master = new SqlConnection(LocalDbSmokeTests.MasterConnection);
        await master.OpenAsync();
#pragma warning disable CA2100
        await using var drop = new SqlCommand(
            $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]", master);
#pragma warning restore CA2100
        await drop.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class LocalDbTestGroup : ICollectionFixture<LocalDbFixture>
{
    public const string Name = "LocalDb";
}
