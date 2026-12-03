// P0 spike for ADR-0015 (key strategy). Throw-away measurement code: it creates a scratch LocalDB database,
// runs five key layouts through the same workload and prints a markdown table. Synthetic data only.
// Usage: dotnet run --project spikes/DataDictionary.Spikes.KeyStrategy -c Release -- [rows] [batchSize]
#pragma warning disable CA2100 // SQL text is built from constants and generated names, never user input.

using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

const string Collation = "Latin1_General_100_CI_AS_SC";
const string MasterConnection =
    "Server=(localdb)\\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=30";

var rows = args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 200_000;
var batchSize = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 1_000;
const int ChildrenPerParent = 4;
const int Lookups = 10_000;

var databaseName = $"KeySpike_{Guid.NewGuid():N}";
var connectionString = $"Server=(localdb)\\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=30";

var variants = new Variant[]
{
    new(1, "Guid clustered, random (Guid.NewGuid)", "Id", "Id", Guid.NewGuid, ClusteredGuid(1, "")),
    new(2, "Guid clustered, SQL sequential (NEWSEQUENTIALID)", null, "Id", null, ClusteredGuid(2, " DEFAULT NEWSEQUENTIALID()")),
    new(3, "Guid clustered, v7 (Guid.CreateVersion7)", "Id", "Id", Guid.CreateVersion7, ClusteredGuid(3, "")),
    new(4, "bigint identity + public Guid v7", "PublicId", "PublicId", Guid.CreateVersion7, BigintWithPublicId(4)),
    new(5, "bigint identity + public Guid random", "PublicId", "PublicId", Guid.NewGuid, BigintWithPublicId(5)),
};

Console.WriteLine($"Key-strategy spike: {rows:N0} parents, {ChildrenPerParent} children each, insert batches of {batchSize:N0}.");
Console.WriteLine($"Database {databaseName}, collation {Collation}.");

var results = new List<Result>();
await ExecuteAsync(MasterConnection, $"CREATE DATABASE [{databaseName}] COLLATE {Collation}");
try
{
    foreach (var variant in variants)
    {
        Console.WriteLine($"Running variant {variant.Number}: {variant.Name} ...");
        results.Add(await RunVariantAsync(variant));
    }
}
finally
{
    SqlConnection.ClearAllPools();
    await ExecuteAsync(MasterConnection,
        $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]");
}

PrintReport(results, rows);
return 0;

// ---------------------------------------------------------------------------------------------------------

async Task<Result> RunVariantAsync(Variant v)
{
    var n = v.Number;
    await using var connection = new SqlConnection(connectionString);
    await connection.OpenAsync();
    await ExecAsync(connection, v.Ddl);

    // Insert parents in OLTP-sized batches, as an application would, so fragmentation effects show.
    var insert = Stopwatch.StartNew();
    using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = $"Parent{n}", BulkCopyTimeout = 0 })
    {
        var table = new DataTable();
        if (v.ClientKeyColumn is not null)
        {
            table.Columns.Add(v.ClientKeyColumn, typeof(Guid));
            bulk.ColumnMappings.Add(v.ClientKeyColumn, v.ClientKeyColumn);
        }

        table.Columns.Add("Code", typeof(string));
        table.Columns.Add("Name", typeof(string));
        bulk.ColumnMappings.Add("Code", "Code");
        bulk.ColumnMappings.Add("Name", "Name");

        for (var done = 0; done < rows; done += batchSize)
        {
            table.Clear();
            var count = Math.Min(batchSize, rows - done);
            for (var i = 0; i < count; i++)
            {
                var row = table.NewRow();
                if (v.ClientKeyColumn is not null)
                {
                    row[v.ClientKeyColumn] = v.NewKey!();
                }

                row["Code"] = $"OBJ{done + i:D8}";
                row["Name"] = $"Synthetic business object {done + i}";
                table.Rows.Add(row);
            }

            await bulk.WriteToServerAsync(table);
        }
    }

    insert.Stop();

    await ExecAsync(connection,
        $"INSERT Child{n}(ParentId, Payload) SELECT p.Id, REPLICATE('x', 50) FROM Parent{n} p CROSS JOIN (VALUES (1),(2),(3),(4)) x(k)");

    var parentPages = await PagesAsync(connection, $"Parent{n}");
    var childPages = await PagesAsync(connection, $"Child{n}");
    var parentFrag = await FragmentationAsync(connection, $"Parent{n}");
    var leafAllocations = Convert.ToInt64(
        await ScalarAsync(connection,
            $"SELECT SUM(leaf_allocation_count) FROM sys.dm_db_index_operational_stats(DB_ID(), OBJECT_ID('Parent{n}'), NULL, NULL)"),
        CultureInfo.InvariantCulture);

    // Point lookups by the key the API would expose.
    var keys = new List<Guid>();
    await using (var sample = new SqlCommand(
        $"SELECT TOP ({Lookups}) {v.LookupColumn} FROM Parent{n} ORDER BY NEWID()", connection))
    await using (var reader = await sample.ExecuteReaderAsync())
    {
        while (await reader.ReadAsync())
        {
            keys.Add(reader.GetGuid(0));
        }
    }

    var lookup = Stopwatch.StartNew();
    await using (var command = new SqlCommand($"SELECT Name FROM Parent{n} WHERE {v.LookupColumn} = @key", connection))
    {
        var parameter = command.Parameters.Add("@key", SqlDbType.UniqueIdentifier);
        foreach (var key in keys)
        {
            parameter.Value = key;
            await command.ExecuteScalarAsync();
        }
    }

    lookup.Stop();

    var join = Stopwatch.StartNew();
    await ScalarAsync(connection,
        $"SELECT COUNT_BIG(*) FROM Parent{n} p JOIN Child{n} c ON c.ParentId = p.Id WHERE p.Code >= 'OBJ00050000' AND p.Code < 'OBJ00100000'");
    join.Stop();

    return new Result(v, insert.Elapsed, parentFrag.Clustered, parentFrag.NonClustered, parentPages.Clustered,
        parentPages.Other, leafAllocations, childPages.Clustered + childPages.Other, lookup.Elapsed, join.Elapsed);
}

static Func<int, string> ClusteredGuid(int n, string idDefault) => _ => $"""
    CREATE TABLE Parent{n} (
        Id uniqueidentifier NOT NULL{idDefault} CONSTRAINT PK_Parent{n} PRIMARY KEY CLUSTERED,
        Code nvarchar(50) NOT NULL,
        Name nvarchar(200) NOT NULL);
    CREATE TABLE Child{n} (
        Id bigint IDENTITY NOT NULL CONSTRAINT PK_Child{n} PRIMARY KEY CLUSTERED,
        ParentId uniqueidentifier NOT NULL CONSTRAINT FK_Child{n}_Parent REFERENCES Parent{n}(Id),
        Payload nvarchar(100) NOT NULL);
    CREATE INDEX IX_Child{n}_ParentId ON Child{n}(ParentId);
    CREATE INDEX IX_Parent{n}_Code ON Parent{n}(Code);
    """;

static Func<int, string> BigintWithPublicId(int n) => _ => $"""
    CREATE TABLE Parent{n} (
        Id bigint IDENTITY NOT NULL CONSTRAINT PK_Parent{n} PRIMARY KEY CLUSTERED,
        PublicId uniqueidentifier NOT NULL CONSTRAINT UQ_Parent{n}_PublicId UNIQUE NONCLUSTERED,
        Code nvarchar(50) NOT NULL,
        Name nvarchar(200) NOT NULL);
    CREATE TABLE Child{n} (
        Id bigint IDENTITY NOT NULL CONSTRAINT PK_Child{n} PRIMARY KEY CLUSTERED,
        ParentId bigint NOT NULL CONSTRAINT FK_Child{n}_Parent REFERENCES Parent{n}(Id),
        Payload nvarchar(100) NOT NULL);
    CREATE INDEX IX_Child{n}_ParentId ON Child{n}(ParentId);
    CREATE INDEX IX_Parent{n}_Code ON Parent{n}(Code);
    """;

async Task ExecuteAsync(string connectionStringToUse, string sql)
{
    await using var connection = new SqlConnection(connectionStringToUse);
    await connection.OpenAsync();
    await ExecAsync(connection, sql);
}

static async Task ExecAsync(SqlConnection connection, string sql)
{
    await using var command = new SqlCommand(sql, connection) { CommandTimeout = 0 };
    await command.ExecuteNonQueryAsync();
}

static async Task<object?> ScalarAsync(SqlConnection connection, string sql)
{
    await using var command = new SqlCommand(sql, connection) { CommandTimeout = 0 };
    return await command.ExecuteScalarAsync();
}

static async Task<(long Clustered, long Other)> PagesAsync(SqlConnection connection, string table)
{
    await using var command = new SqlCommand(
        $"SELECT index_id, SUM(used_page_count) FROM sys.dm_db_partition_stats WHERE object_id = OBJECT_ID('{table}') GROUP BY index_id",
        connection);
    await using var reader = await command.ExecuteReaderAsync();
    long clustered = 0, other = 0;
    while (await reader.ReadAsync())
    {
        var pages = reader.GetInt64(1);
        if (reader.GetInt32(0) == 1)
        {
            clustered += pages;
        }
        else
        {
            other += pages;
        }
    }

    return (clustered, other);
}

static async Task<(double Clustered, double NonClustered)> FragmentationAsync(SqlConnection connection, string table)
{
    // For the NonClustered column: the worst non-clustered index that is keyed on a Guid (PublicId); the Code index is excluded.
    await using var command = new SqlCommand($"""
        SELECT i.index_id, i.name, s.avg_fragmentation_in_percent
        FROM sys.dm_db_index_physical_stats(DB_ID(), OBJECT_ID('{table}'), NULL, NULL, 'LIMITED') s
        JOIN sys.indexes i ON i.object_id = s.object_id AND i.index_id = s.index_id
        WHERE s.alloc_unit_type_desc = 'IN_ROW_DATA'
        """, connection) { CommandTimeout = 0 };
    await using var reader = await command.ExecuteReaderAsync();
    double clustered = 0, nonClustered = 0;
    while (await reader.ReadAsync())
    {
        var name = reader.GetString(1);
        var fragmentation = reader.GetDouble(2);
        if (reader.GetInt32(0) == 1)
        {
            clustered = fragmentation;
        }
        else if (name.StartsWith("UQ_", StringComparison.Ordinal))
        {
            nonClustered = fragmentation;
        }
    }

    return (clustered, nonClustered);
}

static void PrintReport(List<Result> all, int rowCount)
{
    var text = new StringBuilder();
    text.AppendLine();
    text.AppendLine("| # | Layout | Insert s | Rows/s | Clustered frag % | Public-id idx frag % | Parent pages (clustered) | Parent pages (other idx) | Leaf page allocations | Child pages (table + FK idx) | 10k lookups ms | Join ms |");
    text.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
    foreach (var r in all)
    {
        text.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"| {r.Variant.Number} | {r.Variant.Name} | {r.Insert.TotalSeconds:F1} | {rowCount / r.Insert.TotalSeconds:N0} | {r.ClusteredFragmentation:F1} | {r.PublicIdFragmentation:F1} | {r.ParentClusteredPages:N0} | {r.ParentOtherPages:N0} | {r.LeafAllocations:N0} | {r.ChildPages:N0} | {r.Lookup.TotalMilliseconds:F0} | {r.Join.TotalMilliseconds:F0} |"));
    }

    Console.WriteLine(text);
}

sealed record Variant(int Number, string Name, string? ClientKeyColumn, string LookupColumn, Func<Guid>? NewKey, Func<int, string> DdlFactory)
{
    public string Ddl => DdlFactory(Number);
}

sealed record Result(
    Variant Variant,
    TimeSpan Insert,
    double ClusteredFragmentation,
    double PublicIdFragmentation,
    long ParentClusteredPages,
    long ParentOtherPages,
    long LeafAllocations,
    long ChildPages,
    TimeSpan Lookup,
    TimeSpan Join);
