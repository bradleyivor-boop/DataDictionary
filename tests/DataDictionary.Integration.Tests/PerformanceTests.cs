using System.Diagnostics;
using System.Globalization;
using System.Text;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using DataDictionary.Application.Objects;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Shouldly;

namespace DataDictionary.Integration.Tests;

/// <summary>
/// AC-P1-02 and R-NFR-01 (preview): with 100,000 synthetic fields the list, search, sort, filter and tree queries stay under 2 s at the
/// 95th percentile. The data is generated in SQL so this runs in seconds. Results are written to artifacts/perf-p1.md.
/// </summary>
[Collection(LocalDbTestGroup.Name)]
[Trait("Category", "Performance")]
public class PerformanceTests(LocalDbFixture fixture) : IAsyncLifetime
{
    private const int ObjectCount = 1_000;
    private const int FieldsPerObject = 100;
    private const double P95LimitMilliseconds = 2_000;

    private sealed class FixedClock : DataDictionary.Application.Abstractions.IClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    }

    private readonly List<(string Name, double Median, double P95, double Max)> _results = [];
    private Guid _firstObject;
    private Guid _text;
    private Guid _internal;

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        await using (var db = fixture.CreateContext())
        {
            await CatalogueSeeder.SeedAsync(db);
        }

        await SeedAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task SeedAsync()
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        async Task<object?> ScalarAsync(string sql)
        {
#pragma warning disable CA2100
            await using var command = new SqlCommand(sql, connection) { CommandTimeout = 300 };
#pragma warning restore CA2100
            return await command.ExecuteScalarAsync();
        }

        _text = (Guid)(await ScalarAsync("SELECT Id FROM DataTypes WHERE Name = 'Text'"))!;
        _internal = (Guid)(await ScalarAsync("SELECT Id FROM ClassificationLevels WHERE Name = 'Internal'"))!;
        var restricted = (Guid)(await ScalarAsync("SELECT Id FROM ClassificationLevels WHERE Name = 'Restricted'"))!;

        var sql = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"""
            DECLARE @now datetime2(3) = SYSUTCDATETIME();
            CREATE TABLE #Objects (Seq int PRIMARY KEY, Id uniqueidentifier NOT NULL);
            INSERT INTO #Objects (Seq, Id)
            SELECT TOP ({ObjectCount}) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)), NEWID() FROM sys.all_columns a CROSS JOIN sys.all_columns b;

            INSERT INTO DictionaryObjects (Id, Name, LifecycleStatus, IsDeleted, CreatedUtc, ModifiedUtc)
            SELECT Id, CONCAT('Synthetic object ', RIGHT(CONCAT('0000', Seq), 4)), 'Active', 0, @now, @now FROM #Objects;

            INSERT INTO DictionaryObjectRevisions (Id, ObjectId, RevisionNumber, State, ObjectType, IsDeleted, CreatedUtc, ModifiedUtc)
            SELECT NEWID(), Id, 1, 'Draft', 'MasterData', 0, @now, @now FROM #Objects;

            CREATE TABLE #Items (Seq int PRIMARY KEY, Id uniqueidentifier NOT NULL, ObjectId uniqueidentifier NOT NULL);
            INSERT INTO #Items (Seq, Id, ObjectId)
            SELECT TOP ({ObjectCount * FieldsPerObject}) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)), NEWID(), o.Id
            FROM (SELECT TOP ({FieldsPerObject}) 1 AS n FROM sys.all_columns) f CROSS JOIN #Objects o;

            INSERT INTO DictionaryItems (Id, ObjectId, FieldName, LifecycleStatus, IsDeleted, CreatedUtc, ModifiedUtc)
            SELECT Id, ObjectId, CONCAT('Field', RIGHT(CONCAT('000000', Seq), 6)), 'Active', 0, @now, @now FROM #Items;

            INSERT INTO DictionaryItemRevisions
                (Id, ItemId, RevisionNumber, State, FieldLabel, DataTypeId, ClassificationId, Requirement, IsNullable, IsUnique, IsKey, IsCriticalDataElement,
                 PatternDialect, ExternalIdentifier, ExternalIdUnique, MinOccurs, MaxOccurs, ProtectionTreatment, ContainsPii, PiiCategory, MaskingRule,
                 SpecialCategory, IsDeleted, CreatedUtc, ModifiedUtc)
            SELECT NEWID(), Id, 1, 'Draft', CONCAT('Synthetic field label ', Seq), '{_text}',
                   CASE WHEN Seq % 3 = 0 THEN '{_internal}' WHEN Seq % 7 = 0 THEN '{restricted}' ELSE NULL END,
                   'Optional', 1, 0, 0, CASE WHEN Seq % 50 = 0 THEN 1 ELSE 0 END, 'Ecma', 0, 0, 0, 1, 'None',
                   CASE WHEN Seq % 10 = 0 THEN 1 ELSE 0 END, CASE WHEN Seq % 10 = 0 THEN 'Email' ELSE 'None' END,
                   CASE WHEN Seq % 10 = 0 THEN 'mask' ELSE NULL END, 'None', 0, @now, @now
            FROM #Items;

            SELECT TOP 1 Id FROM #Objects ORDER BY Seq;
            """).ToString();
        _firstObject = (Guid)(await ScalarAsync(sql))!;

        (await ScalarAsync("SELECT COUNT(*) FROM DictionaryItems")).ShouldBe(ObjectCount * FieldsPerObject);
    }

    private async Task MeasureAsync(string name, Func<Task> action, int runs = 15)
    {
        await action(); // warm-up: plan compilation and caches are not what a user feels on every request
        var times = new List<double>();
        for (var i = 0; i < runs; i++)
        {
            var watch = Stopwatch.StartNew();
            await action();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        var p95 = times[(int)Math.Ceiling(times.Count * 0.95) - 1];
        _results.Add((name, times[times.Count / 2], p95, times[^1]));
    }

    private async Task<T> WithAsync<T>(Func<DataDictionaryDbContext, Task<T>> action)
    {
        await using var db = fixture.CreateContext();
        return await action(db);
    }

    [Fact]
    public async Task NF_PERF_01_Lists_search_sort_filter_and_tree_stay_under_two_seconds_with_100000_fields()
    {
        var firstPage = new PagedQuery(null, null, false, 0, 25);

        Task Items(ItemQuery query) => WithAsync(db => new ItemStore(db, new FixedClock()).ListAsync(query, true, false, CancellationToken.None));

        await MeasureAsync("Field list, first page", () => Items(new ItemQuery(null, firstPage)));
        await MeasureAsync("Field list, deep page (offset 99,000)", () => Items(new ItemQuery(null, new PagedQuery(null, null, false, 99_000, 25))));
        await MeasureAsync("Field list, search by name", () => Items(new ItemQuery(null, new PagedQuery("Field05000", null, false, 0, 25))));
        await MeasureAsync("Field list, search by label (matches many)", () => Items(new ItemQuery(null, new PagedQuery("label 99", null, false, 0, 25))));
        foreach (var column in new[] { "FieldName", "ObjectName", "FieldLabel", "Requirement", "ContainsPii", "RevisionState" })
        {
            await MeasureAsync($"Field list, sort by {column} descending", () => Items(new ItemQuery(null, new PagedQuery(null, column, true, 0, 25))));
        }

        await MeasureAsync("Field list, one object's fields", () => Items(new ItemQuery(_firstObject, firstPage)));
        await MeasureAsync("Field list, filtered by classification", () => Items(new ItemQuery(null, firstPage) { ClassificationId = _internal }));
        await MeasureAsync("Field list, filtered by data type", () => Items(new ItemQuery(null, firstPage) { DataTypeId = _text }));

        Task Objects(PagedQuery query) => WithAsync(db => new ObjectStore(db).ListAsync(query, ObjectFilter.None, true, false, CancellationToken.None));
        await MeasureAsync("Object list, first page", () => Objects(firstPage));
        await MeasureAsync("Object list, search", () => Objects(new PagedQuery("object 05", null, false, 0, 25)));
        await MeasureAsync("Object list, sort by owners", () => Objects(new PagedQuery(null, "OwnerCount", true, 0, 25)));

        await MeasureAsync("Object page: summary counts", () => WithAsync(db => new ObjectStore(db).GetAsync(_firstObject, true, CancellationToken.None)));
        await MeasureAsync("Object page: tree (100 fields)", () => WithAsync(db => new CompositionStore(db).TreeAsync(_firstObject, true, CancellationToken.None)));
        await MeasureAsync("Object page: all-fields list (100 fields)", () => WithAsync(db => new CompositionStore(db).CanonicalListAsync(_firstObject, true, CancellationToken.None)));

        Task Catalogue(CatalogueKind kind) => WithAsync(db => new CatalogueStore(db).ListAsync(kind, firstPage, CancellationToken.None));
        await MeasureAsync("Reference data list with used-by counts: data types", () => Catalogue(CatalogueKind.DataType));
        await MeasureAsync("Reference data list with used-by counts: classification", () => Catalogue(CatalogueKind.Classification));
        await MeasureAsync("Reference data list with used-by counts: retention", () => Catalogue(CatalogueKind.Retention));

        await MeasureAsync("Open one field", async () =>
        {
            var page = await WithAsync(db => new ItemStore(db, new FixedClock()).ListAsync(new ItemQuery(null, new PagedQuery(null, null, false, 50_000, 1)), true, false, CancellationToken.None));
            await WithAsync(db => new ItemStore(db, new FixedClock()).GetAsync(page.Items[0].Id, true, CancellationToken.None));
        });

        WriteReport();
        _results.Where(r => r.P95 >= P95LimitMilliseconds).Select(r => $"{r.Name}: {r.P95:F0} ms").ShouldBeEmpty("queries over the limit");
    }

    private void WriteReport()
    {
        var root = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !File.Exists(Path.Combine(root, "DataDictionary.slnx")); i++)
        {
            root = Path.GetFullPath(Path.Combine(root, ".."));
        }

        var folder = Path.Combine(root, "artifacts");
        Directory.CreateDirectory(folder);
        var report = new StringBuilder()
            .AppendLine("# P1 performance: 100,000 synthetic fields (AC-P1-02, R-NFR-01 preview)")
            .AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"{ObjectCount:N0} objects, {ObjectCount * FieldsPerObject:N0} fields, local SQL Server LocalDB, server-side query time (not browser rendering). Limit: 95th percentile under {P95LimitMilliseconds:N0} ms.")
            .AppendLine()
            .AppendLine("| Query | Median ms | 95th percentile ms | Slowest ms |")
            .AppendLine("|---|---:|---:|---:|");
        foreach (var (name, median, p95, max) in _results)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"| {name} | {median:F0} | {p95:F0} | {max:F0} |");
        }

        File.WriteAllText(Path.Combine(folder, "perf-p1.md"), report.ToString());
    }
}
