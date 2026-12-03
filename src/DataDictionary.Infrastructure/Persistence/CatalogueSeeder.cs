using DataDictionary.Domain.Catalogues;
using Microsoft.EntityFrameworkCore;

namespace DataDictionary.Infrastructure.Persistence;

/// <summary>
/// Synthetic starter catalogues (ADR-0009). Classification levels and retention schedules are PLACEHOLDERS until Security and
/// Privacy supply the real scheme and schedules (V3, V5, AC-P1-16); their names say so. Idempotent: only adds what is missing.
/// </summary>
public static class CatalogueSeeder
{
    private const string Approval = "PLACEHOLDER-SEED";

    public static async Task SeedAsync(DataDictionaryDbContext db, CancellationToken cancellationToken = default)
    {
        var seed = new CatalogueChange("Synthetic seed", Approval);

        if (!await db.ClassificationLevels.AnyAsync(cancellationToken))
        {
            string[] levels = ["Public", "Internal", "Confidential", "Restricted"];
            for (var rank = 0; rank < levels.Length; rank++)
            {
                db.ClassificationLevels.Add(ClassificationLevel.Create(levels[rank], rank, ClassificationLevel.PlaceholderSeedNote, seed));
            }
        }

        if (!await db.RetentionSchedules.AnyAsync(cancellationToken))
        {
            db.RetentionSchedules.Add(RetentionSchedule.Create("PLACEHOLDER - 7 years after contract end", 2557, "End of contract", DisposalAction.Delete, "Placeholder, not legal advice", seed));
            db.RetentionSchedules.Add(RetentionSchedule.Create("PLACEHOLDER - indefinite, review", null, null, DisposalAction.Review, "Placeholder, not legal advice", seed));
        }

        if (!await db.DataTypes.AnyAsync(cancellationToken))
        {
            var change = new CatalogueChange("Synthetic seed");
            var platform = Platform.Create("SQL Server", "Synthetic seed platform");
            db.Platforms.Add(platform);

            db.DataTypes.Add(DataType.Create(null, "Text", LogicalType.String, true, false, change));
            db.DataTypes.Add(DataType.Create(null, "Whole number", LogicalType.Integer, false, false, change));
            db.DataTypes.Add(DataType.Create(null, "Decimal number", LogicalType.Decimal, false, true, change));
            db.DataTypes.Add(DataType.Create(null, "Yes/No", LogicalType.Boolean, false, false, change));
            db.DataTypes.Add(DataType.Create(null, "Date", LogicalType.Date, false, false, change));
            db.DataTypes.Add(DataType.Create(null, "Date and time", LogicalType.DateTime, false, false, change));
            db.DataTypes.Add(DataType.Create(platform.Id, "nvarchar", LogicalType.String, true, false, change));
            db.DataTypes.Add(DataType.Create(platform.Id, "int", LogicalType.Integer, false, false, change));
            db.DataTypes.Add(DataType.Create(platform.Id, "decimal", LogicalType.Decimal, false, true, change));
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
