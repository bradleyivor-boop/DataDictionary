namespace DataDictionary.Web.Spikes;

/// <summary>One synthetic dictionary-style row for the grid spike (ADR-0003 spike, AC-P0-11). Not real data.</summary>
public sealed record SyntheticItem(
    Guid Id,
    string ObjectName,
    string FieldName,
    string BusinessLabel,
    string DataType,
    string Classification,
    string Status,
    bool ContainsPii,
    DateOnly LastReviewedOn);

/// <summary>
/// 100 000 deterministic synthetic rows held in memory, queried the way a database would be:
/// filter, sort and page all happen here, never in the browser. Throw-away spike code, removed once ADR-0018 is accepted.
/// </summary>
public sealed class SyntheticItemSource
{
    public const int RowCount = 100_000;

    private static readonly string[] Domains = ["Customer", "Product", "Order", "Invoice", "Supplier", "Employee", "Asset", "Contract"];
    private static readonly string[] Parts = ["Id", "Name", "Code", "Status", "Amount", "Date", "Address", "Email", "Type", "Reference"];
    private static readonly string[] DataTypes = ["String", "Integer", "Decimal", "Date", "Boolean", "Guid"];
    private static readonly string[] Classifications = ["Public", "Internal", "Confidential", "Restricted"];
    private static readonly string[] Statuses = ["Draft", "Proposed", "Approved", "Deprecated"];

    private readonly SyntheticItem[] _items;

    public SyntheticItemSource()
    {
        var random = new Random(20261203);
        var baseDate = new DateOnly(2026, 1, 1);
        var idBytes = new byte[16];
        _items = new SyntheticItem[RowCount];
        for (var i = 0; i < _items.Length; i++)
        {
            random.NextBytes(idBytes);
            var domain = Domains[random.Next(Domains.Length)];
            var part = Parts[random.Next(Parts.Length)];
            var objectName = $"{domain}{random.Next(1, 400):D3}";
            _items[i] = new SyntheticItem(
                new Guid(idBytes),
                objectName,
                $"{objectName}.{part}{i}",
                $"{domain} {part.ToUpperInvariant()} {i}",
                DataTypes[random.Next(DataTypes.Length)],
                Classifications[random.Next(Classifications.Length)],
                Statuses[random.Next(Statuses.Length)],
                random.Next(10) == 0,
                baseDate.AddDays(random.Next(365)));
        }
    }

    public (IReadOnlyList<SyntheticItem> Page, int Total) Query(
        string? search, string? sortBy, bool descending, int page, int pageSize)
    {
        IEnumerable<SyntheticItem> query = _items;
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(i =>
                i.ObjectName.Contains(search, StringComparison.OrdinalIgnoreCase)
                || i.FieldName.Contains(search, StringComparison.OrdinalIgnoreCase)
                || i.BusinessLabel.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        var filtered = query as SyntheticItem[] ?? query.ToArray();

        IEnumerable<SyntheticItem> ordered = filtered;
        if (!string.IsNullOrEmpty(sortBy))
        {
            Func<SyntheticItem, object> key = sortBy switch
            {
                nameof(SyntheticItem.ObjectName) => i => i.ObjectName,
                nameof(SyntheticItem.FieldName) => i => i.FieldName,
                nameof(SyntheticItem.BusinessLabel) => i => i.BusinessLabel,
                nameof(SyntheticItem.DataType) => i => i.DataType,
                nameof(SyntheticItem.Classification) => i => i.Classification,
                nameof(SyntheticItem.Status) => i => i.Status,
                nameof(SyntheticItem.ContainsPii) => i => i.ContainsPii,
                nameof(SyntheticItem.LastReviewedOn) => i => i.LastReviewedOn,
                _ => i => i.Id,
            };
            ordered = descending
                ? filtered.OrderByDescending(key, ValueComparer.Instance)
                : filtered.OrderBy(key, ValueComparer.Instance);
        }

        return (ordered.Skip(page * pageSize).Take(pageSize).ToArray(), filtered.Length);
    }

    private sealed class ValueComparer : IComparer<object>
    {
        public static readonly ValueComparer Instance = new();

        public int Compare(object? x, object? y) => x is string a && y is string b
            ? string.Compare(a, b, StringComparison.OrdinalIgnoreCase)
            : Comparer<object>.Default.Compare(x!, y!);
    }
}
