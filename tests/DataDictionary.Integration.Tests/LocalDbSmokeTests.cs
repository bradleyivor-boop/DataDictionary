using Microsoft.Data.SqlClient;
using Shouldly;

namespace DataDictionary.Integration.Tests;

/// <summary>
/// Integration harness uses SQL Server LocalDB instead of Testcontainers (ADR-0002).
/// Fails, rather than skips, when LocalDB is not installed.
/// </summary>
public class LocalDbSmokeTests
{
    public const string MasterConnection =
        "Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=30";

    [Fact]
    public async Task IT_DB_01_LocalDB_is_reachable()
    {
        await using var connection = new SqlConnection(MasterConnection);
        await connection.OpenAsync();

        await using var command = new SqlCommand("SELECT 1", connection);
        var result = await command.ExecuteScalarAsync();

        result.ShouldBe(1);
    }
}
