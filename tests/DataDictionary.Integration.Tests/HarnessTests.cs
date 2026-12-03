using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class HarnessTests(LocalDbFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
#pragma warning disable CA2100
        await using var command = new SqlCommand(sql, connection);
#pragma warning restore CA2100
        return await command.ExecuteScalarAsync();
    }

    [Fact]
    public async Task IT_DB_01_Database_is_created_with_the_project_collation()
    {
        var collation = await ScalarAsync("SELECT CONVERT(nvarchar(128), DATABASEPROPERTYEX(DB_NAME(), 'Collation'))");

        collation.ShouldBe("Latin1_General_100_CI_AS_SC");
    }

    [Fact]
    public async Task IT_DB_01_Migrations_are_applied_by_the_harness()
    {
        await using var context = fixture.CreateContext();

        (await context.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
        (await ScalarAsync("SELECT COUNT(*) FROM sys.tables WHERE name = '__EFMigrationsHistory'")).ShouldBe(1);
    }

    [Fact]
    public async Task IT_DB_01_Reset_empties_tables_between_tests()
    {
        await ScalarAsync("IF OBJECT_ID('dbo.HarnessProbe') IS NULL CREATE TABLE dbo.HarnessProbe (Id int NOT NULL PRIMARY KEY)");
        await ScalarAsync("INSERT INTO dbo.HarnessProbe (Id) VALUES (1)");
        (await ScalarAsync("SELECT COUNT(*) FROM dbo.HarnessProbe")).ShouldBe(1);

        await fixture.ResetAsync();

        (await ScalarAsync("SELECT COUNT(*) FROM dbo.HarnessProbe")).ShouldBe(0);
    }
}
