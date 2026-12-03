using System.Linq.Expressions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Domain.Catalogues;
using DataDictionary.Domain.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DataDictionary.Infrastructure.Persistence;

public sealed class CatalogueStore(DataDictionaryDbContext db, DbGate gate) : ICatalogueStore
{
    public CatalogueStore(DataDictionaryDbContext db) : this(db, new DbGate())
    {
    }

    public Task<PagedResult<CatalogueEntry>> ListAsync(CatalogueKind kind, PagedQuery query, CancellationToken cancellationToken) =>
        gate.RunAsync(async () =>
        {
            var result = await ListAsyncCore(kind, query, cancellationToken);
            await FillUsageAsync(kind, result.Items, cancellationToken);
            return result;
        });

    public Task<CatalogueEntry?> GetAsync(CatalogueKind kind, Guid id, CancellationToken cancellationToken) =>
        gate.RunAsync(async () =>
        {
            var entry = await GetAsyncCore(kind, id, cancellationToken);
            if (entry is not null)
            {
                await FillUsageAsync(kind, [entry], cancellationToken);
            }

            return entry;
        });

    public Task<CatalogueEntry> SaveAsync(CatalogueKind kind, CatalogueEntry entry, CancellationToken cancellationToken) =>
        gate.RunAsync(() => SaveAsyncCore(kind, entry, cancellationToken));

    public Task DeleteAsync(CatalogueKind kind, Guid id, string? rowVersion, CancellationToken cancellationToken) =>
        gate.RunAsync(() => DeleteAsyncCore(kind, id, rowVersion, cancellationToken));

    public Task<IReadOnlyList<LookupItem>> LookupAsync(CatalogueKind kind, CancellationToken cancellationToken) =>
        gate.RunAsync(() => LookupAsyncCore(kind, cancellationToken));

    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    /// <summary>Counts, per entry, the objects and fields that use it, so the list can say "used by N" and link to them.</summary>
    private async Task FillUsageAsync(CatalogueKind kind, IReadOnlyList<CatalogueEntry> entries, CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var ids = entries.Select(e => e.Id).ToList();
        var objects = new Dictionary<Guid, int>();
        var fields = new Dictionary<Guid, int>();

        switch (kind)
        {
            case CatalogueKind.Platform:
                objects = await CountObjectsAsync(r => r.GoldenRecordPlatformId, ids, cancellationToken);
                fields = await CountFieldsAsync(r => r.PlatformId, ids, cancellationToken);
                break;
            case CatalogueKind.Domain:
                objects = await db.DictionaryObjects.AsNoTracking().Where(o => o.DomainId != null && ids.Contains(o.DomainId.Value))
                    .GroupBy(o => o.DomainId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, cancellationToken);
                break;
            case CatalogueKind.DataType:
                fields = await CountFieldsAsync(r => r.DataTypeId, ids, cancellationToken);
                break;
            case CatalogueKind.Classification:
                fields = await CountFieldsAsync(r => r.ClassificationId, ids, cancellationToken);
                break;
            case CatalogueKind.Retention:
                objects = await CountObjectsAsync(r => r.RetentionScheduleId, ids, cancellationToken);
                fields = await CountFieldsAsync(r => r.RetentionScheduleId, ids, cancellationToken);
                break;
            case CatalogueKind.Glossary:
                fields = await CountFieldsAsync(r => r.GlossaryTermId, ids, cancellationToken);
                break;
            default:
                break;
        }

        foreach (var entry in entries)
        {
            entry.UsedByObjects = objects.GetValueOrDefault(entry.Id);
            entry.UsedByFields = fields.GetValueOrDefault(entry.Id);
        }
    }

    private async Task<Dictionary<Guid, int>> CountObjectsAsync(Expression<Func<DataDictionary.Domain.Dictionary.DictionaryObjectRevision, Guid?>> key, List<Guid> ids, CancellationToken cancellationToken)
    {
        var rows = await db.DictionaryObjectRevisions.AsNoTracking()
            .Where(r => r.State != DataDictionary.Domain.Dictionary.RevisionState.Superseded)
            .Select(r => new { Key = EF.Property<Guid?>(r, ((MemberExpression)key.Body).Member.Name), r.ObjectId })
            .Where(r => r.Key != null && ids.Contains(r.Key.Value)).ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.Key!.Value).ToDictionary(g => g.Key, g => g.Select(r => r.ObjectId).Distinct().Count());
    }

    private async Task<Dictionary<Guid, int>> CountFieldsAsync(Expression<Func<DataDictionary.Domain.Dictionary.DictionaryItemRevision, Guid?>> key, List<Guid> ids, CancellationToken cancellationToken)
    {
        var rows = await db.DictionaryItemRevisions.AsNoTracking()
            .Where(r => r.State != DataDictionary.Domain.Dictionary.RevisionState.Superseded)
            .Select(r => new { Key = EF.Property<Guid?>(r, ((MemberExpression)key.Body).Member.Name), r.ItemId })
            .Where(r => r.Key != null && ids.Contains(r.Key.Value)).ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.Key!.Value).ToDictionary(g => g.Key, g => g.Select(r => r.ItemId).Distinct().Count());
    }

    private async Task<PagedResult<CatalogueEntry>> ListAsyncCore(CatalogueKind kind, PagedQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        var parents = await ParentNamesAsync(kind, cancellationToken);

        switch (kind)
        {
            case CatalogueKind.Platform:
                return await PageAsync(db.Platforms.AsNoTracking(), p => p.Name, search, query,
                    SortPlatform, p => ToEntry(p), cancellationToken);
            case CatalogueKind.Domain:
                return await PageAsync(db.DataDomains.AsNoTracking(), d => d.Name, search, query,
                    SortDomain, d => ToEntry(d, parents), cancellationToken);
            case CatalogueKind.DataType:
                return await PageAsync(db.DataTypes.AsNoTracking(), t => t.Name, search, query,
                    SortDataType, t => ToEntry(t, parents), cancellationToken);
            case CatalogueKind.Classification:
                return await PageAsync(db.ClassificationLevels.AsNoTracking(), c => c.Name, search, query,
                    SortClassification, c => ToEntry(c), cancellationToken);
            case CatalogueKind.Retention:
                return await PageAsync(db.RetentionSchedules.AsNoTracking(), r => r.Name, search, query,
                    SortRetention, r => ToEntry(r), cancellationToken);
            case CatalogueKind.Glossary:
                return await PageAsync(db.GlossaryTerms.AsNoTracking(), g => g.Name, search, query,
                    SortGlossary, g => ToEntry(g), cancellationToken);
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private async Task<CatalogueEntry?> GetAsyncCore(CatalogueKind kind, Guid id, CancellationToken cancellationToken)
    {
        var parents = await ParentNamesAsync(kind, cancellationToken);
        return kind switch
        {
            CatalogueKind.Platform => (await db.Platforms.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken)) is { } e ? ToEntry(e) : null,
            CatalogueKind.Domain => (await db.DataDomains.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken)) is { } e ? ToEntry(e, parents) : null,
            CatalogueKind.DataType => (await db.DataTypes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken)) is { } e ? ToEntry(e, parents) : null,
            CatalogueKind.Classification => (await db.ClassificationLevels.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken)) is { } e ? ToEntry(e) : null,
            CatalogueKind.Retention => (await db.RetentionSchedules.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken)) is { } e ? ToEntry(e) : null,
            CatalogueKind.Glossary => (await db.GlossaryTerms.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, cancellationToken)) is { } e ? ToEntry(e) : null,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private async Task<CatalogueEntry> SaveAsyncCore(CatalogueKind kind, CatalogueEntry entry, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear(); // a previous rule failure may have left a half-edited entity tracked
        var isNew = entry.Id == Guid.Empty;
        var change = new CatalogueChange(entry.ChangeNote ?? "", entry.ApprovalReference);
        Entity saved;

        switch (kind)
        {
            case CatalogueKind.Platform:
            {
                var platform = isNew ? Platform.Create(entry.Name, entry.Description) : await LoadAsync(db.Platforms, entry, cancellationToken);
                if (isNew) { db.Platforms.Add(platform); } else { platform.Update(entry.Name, entry.Description, entry.IsActive); }
                saved = platform;
                break;
            }

            case CatalogueKind.Domain:
            {
                var tree = await db.DataDomains.Select(d => new DomainNode(d.Id, d.ParentDomainId, d.Name)).ToListAsync(cancellationToken);
                if (isNew)
                {
                    var domain = DataDomain.Create(entry.ParentId, entry.Name, entry.Description, change, tree);
                    db.DataDomains.Add(domain);
                    saved = domain;
                }
                else
                {
                    var domain = await LoadAsync(db.DataDomains, entry, cancellationToken);
                    domain.Update(entry.ParentId, entry.Name, entry.Description, entry.IsActive, change, tree);
                    saved = domain;
                }

                break;
            }

            case CatalogueKind.DataType:
            {
                var logical = ParseEnum<LogicalType>(entry.LogicalType, "Logical type");
                if (entry.ParentId is { } platformId && !await db.Platforms.AnyAsync(p => p.Id == platformId, cancellationToken))
                {
                    throw new RuleViolationException("R-CAT-01", "The chosen platform does not exist.");
                }

                if (isNew)
                {
                    var type = DataType.Create(entry.ParentId, entry.Name, logical, entry.HasLength, entry.HasPrecisionScale, change);
                    db.DataTypes.Add(type);
                    saved = type;
                }
                else
                {
                    var type = await LoadAsync(db.DataTypes, entry, cancellationToken);
                    type.Update(entry.ParentId, entry.Name, logical, entry.HasLength, entry.HasPrecisionScale, entry.IsActive, change);
                    saved = type;
                }

                break;
            }

            case CatalogueKind.Classification:
            {
                if (isNew)
                {
                    var level = ClassificationLevel.Create(entry.Name, entry.Rank, entry.Description, change);
                    db.ClassificationLevels.Add(level);
                    saved = level;
                }
                else
                {
                    var level = await LoadAsync(db.ClassificationLevels, entry, cancellationToken);
                    level.Update(entry.Name, entry.Rank, entry.Description, entry.IsActive, change);
                    saved = level;
                }

                break;
            }

            case CatalogueKind.Retention:
            {
                var disposal = ParseEnum<DisposalAction>(entry.DisposalAction, "Disposal action");
                if (isNew)
                {
                    var schedule = RetentionSchedule.Create(entry.Name, entry.RetentionPeriodDays, entry.TriggerEvent, disposal, entry.LegalBasis, change);
                    db.RetentionSchedules.Add(schedule);
                    saved = schedule;
                }
                else
                {
                    var schedule = await LoadAsync(db.RetentionSchedules, entry, cancellationToken);
                    schedule.Update(entry.Name, entry.RetentionPeriodDays, entry.TriggerEvent, disposal, entry.LegalBasis, entry.IsActive, change);
                    saved = schedule;
                }

                break;
            }

            case CatalogueKind.Glossary:
            {
                var term = isNew ? GlossaryTerm.Create(entry.Name, entry.Description, entry.Synonyms) : await LoadAsync(db.GlossaryTerms, entry, cancellationToken);
                if (isNew) { db.GlossaryTerms.Add(term); } else { term.Update(entry.Name, entry.Description, entry.Synonyms, entry.IsActive); }
                saved = term;
                break;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }

        await SaveChangesAsync(kind, cancellationToken);
        return (await GetAsyncCore(kind, saved.Id, cancellationToken))!;
    }

    private async Task DeleteAsyncCore(CatalogueKind kind, Guid id, string? rowVersion, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var (entity, name, usage) = await FindForDeleteAsync(kind, id, cancellationToken);
        if (kind == CatalogueKind.Domain)
        {
            DomainTree.EnsureCanDelete(name, usage);
        }
        else
        {
            CatalogueRules.EnsureCanDelete(name, usage);
        }

        UseOriginalRowVersion(entity, rowVersion);
        entity.MarkDeleted();
        await SaveChangesAsync(kind, cancellationToken);
    }

    private async Task<IReadOnlyList<LookupItem>> LookupAsyncCore(CatalogueKind kind, CancellationToken cancellationToken) => kind switch
    {
        CatalogueKind.DataType => await db.Platforms.AsNoTracking().OrderBy(p => p.Name).Select(p => new LookupItem(p.Id, p.Name)).ToListAsync(cancellationToken),
        CatalogueKind.Domain => await db.DataDomains.AsNoTracking().OrderBy(d => d.Name).Select(d => new LookupItem(d.Id, d.Name)).ToListAsync(cancellationToken),
        _ => [],
    };

    private async Task<(Entity Entity, string Name, int Usage)> FindForDeleteAsync(CatalogueKind kind, Guid id, CancellationToken cancellationToken)
    {
        NotFoundException Missing() => new($"{CatalogueKinds.Title(kind)} entry {id} was not found.");

        switch (kind)
        {
            case CatalogueKind.Platform:
            {
                var e = await db.Platforms.FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw Missing();
                return (e, e.Name, await db.DataTypes.CountAsync(t => t.PlatformId == id, cancellationToken)
                    + await db.DictionaryObjectRevisions.CountAsync(r => r.GoldenRecordPlatformId == id, cancellationToken)
                    + await db.DictionaryItemRevisions.CountAsync(r => r.PlatformId == id, cancellationToken));
            }

            case CatalogueKind.Domain:
            {
                var e = await db.DataDomains.FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw Missing();
                return (e, e.Name, await db.DataDomains.CountAsync(d => d.ParentDomainId == id, cancellationToken)
                    + await db.DictionaryObjects.CountAsync(o => o.DomainId == id, cancellationToken));
            }

            case CatalogueKind.DataType:
            {
                var e = await db.DataTypes.FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw Missing();
                return (e, e.Name, await db.DictionaryItemRevisions.CountAsync(r => r.DataTypeId == id, cancellationToken));
            }

            case CatalogueKind.Classification:
            {
                var e = await db.ClassificationLevels.FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw Missing();
                return (e, e.Name, await db.DictionaryItemRevisions.CountAsync(r => r.ClassificationId == id, cancellationToken));
            }

            case CatalogueKind.Retention:
            {
                var e = await db.RetentionSchedules.FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw Missing();
                return (e, e.Name, await db.DictionaryObjectRevisions.CountAsync(r => r.RetentionScheduleId == id, cancellationToken)
                    + await db.DictionaryItemRevisions.CountAsync(r => r.RetentionScheduleId == id, cancellationToken));
            }

            case CatalogueKind.Glossary:
            {
                var e = await db.GlossaryTerms.FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw Missing();
                return (e, e.Name, await db.DictionaryItemRevisions.CountAsync(r => r.GlossaryTermId == id, cancellationToken));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private async Task<T> LoadAsync<T>(DbSet<T> set, CatalogueEntry entry, CancellationToken cancellationToken) where T : Entity
    {
        var entity = await set.FirstOrDefaultAsync(e => e.Id == entry.Id, cancellationToken)
            ?? throw new NotFoundException($"Entry {entry.Id} was not found; it may have been deleted.");
        UseOriginalRowVersion(entity, entry.RowVersion);
        return entity;
    }

    /// <summary>Makes the save fail if the row changed since the caller read it (IT-DB-04).</summary>
    private void UseOriginalRowVersion(Entity entity, string? rowVersion)
    {
        if (string.IsNullOrEmpty(rowVersion))
        {
            throw new RuleViolationException("R-CAT-01", "The row version is required to change an existing entry; reload it and try again.");
        }

        db.Entry(entity).Property(nameof(Entity.RowVersion)).OriginalValue = Convert.FromBase64String(rowVersion);
    }

    private async Task SaveChangesAsync(CatalogueKind kind, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            var rule = kind switch
            {
                CatalogueKind.Domain => "R-DOM-01",
                CatalogueKind.Glossary => "R-GLO-01",
                _ => "R-CAT-01",
            };
            throw new RuleViolationException(rule, "An entry with this name already exists.");
        }
        finally
        {
            // The context lives as long as a Blazor circuit; never let a later operation see this one's cached rows.
            db.ChangeTracker.Clear();
        }
    }

    private static TEnum ParseEnum<TEnum>(string? value, string field) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new RuleViolationException("R-CAT-01", $"{field} must be one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");

    private async Task<Dictionary<Guid, string>> ParentNamesAsync(CatalogueKind kind, CancellationToken cancellationToken) => kind switch
    {
        CatalogueKind.Domain => await db.DataDomains.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken),
        CatalogueKind.DataType => await db.Platforms.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken),
        _ => [],
    };

    private static async Task<PagedResult<CatalogueEntry>> PageAsync<T>(
        IQueryable<T> source,
        Expression<Func<T, string>> name,
        string? search,
        PagedQuery query,
        Func<string?, Expression<Func<T, object?>>?> sortKey,
        Func<T, CatalogueEntry> map,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(search))
        {
            var parameter = name.Parameters[0];
            var contains = Expression.Call(name.Body, nameof(string.Contains), null, Expression.Constant(search));
            source = source.Where(Expression.Lambda<Func<T, bool>>(contains, parameter));
        }

        var total = await source.CountAsync(cancellationToken);
        // Only the whitelisted sort keys are ever used; anything else sorts by Name, and only "Name" itself honours descending.
        var key = sortKey(query.SortBy);
        var descending = query.Descending && (key is not null || Key(query.SortBy) == "name");
        key ??= Expression.Lambda<Func<T, object?>>(Expression.Convert(name.Body, typeof(object)), name.Parameters);
        var ordered = descending ? source.OrderByDescending(key) : source.OrderBy(key);

        var page = await ordered.Skip(query.SafeSkip).Take(query.SafeTake).ToListAsync(cancellationToken);
        return new PagedResult<CatalogueEntry>(page.Select(map).ToList(), total);
    }

    private static Expression<Func<Platform, object?>>? SortPlatform(string? by) => Key(by) switch
    {
        "description" => p => p.Description,
        "isactive" => p => p.IsActive,
        _ => null,
    };

    private static Expression<Func<DataDomain, object?>>? SortDomain(string? by) => Key(by) switch
    {
        "description" => d => d.Description,
        "isactive" => d => d.IsActive,
        _ => null,
    };

    private static Expression<Func<DataType, object?>>? SortDataType(string? by) => Key(by) switch
    {
        "logicaltype" => t => t.LogicalType,
        "isactive" => t => t.IsActive,
        _ => null,
    };

    private static Expression<Func<ClassificationLevel, object?>>? SortClassification(string? by) => Key(by) switch
    {
        "rank" => c => c.Rank,
        "isactive" => c => c.IsActive,
        _ => null,
    };

    private static Expression<Func<RetentionSchedule, object?>>? SortRetention(string? by) => Key(by) switch
    {
        "retentionperioddays" => r => r.RetentionPeriodDays,
        "disposalaction" => r => r.DisposalAction,
        "isactive" => r => r.IsActive,
        _ => null,
    };

    private static Expression<Func<GlossaryTerm, object?>>? SortGlossary(string? by) => Key(by) switch
    {
        "synonyms" => g => g.Synonyms,
        "isactive" => g => g.IsActive,
        _ => null,
    };

    private static string? Key(string? by) => by?.Trim().ToLowerInvariant();

    private static string Version(Entity e) => Convert.ToBase64String(e.RowVersion);

    private static CatalogueEntry ToEntry(Platform e) => new()
    {
        Id = e.Id, Name = e.Name, Description = e.Description, IsActive = e.IsActive, RowVersion = Version(e),
    };

    private static CatalogueEntry ToEntry(DataDomain e, Dictionary<Guid, string> names) => new()
    {
        Id = e.Id, Name = e.Name, Description = e.Description, IsActive = e.IsActive, RowVersion = Version(e),
        ParentId = e.ParentDomainId, ParentName = e.ParentDomainId is { } p && names.TryGetValue(p, out var n) ? n : null,
    };

    private static CatalogueEntry ToEntry(DataType e, Dictionary<Guid, string> names) => new()
    {
        Id = e.Id, Name = e.Name, IsActive = e.IsActive, RowVersion = Version(e),
        ParentId = e.PlatformId, ParentName = e.PlatformId is { } p && names.TryGetValue(p, out var n) ? n : null,
        LogicalType = e.LogicalType.ToString(), HasLength = e.HasLength, HasPrecisionScale = e.HasPrecisionScale,
    };

    private static CatalogueEntry ToEntry(ClassificationLevel e) => new()
    {
        Id = e.Id, Name = e.Name, Description = e.Description, IsActive = e.IsActive, RowVersion = Version(e), Rank = e.Rank,
    };

    private static CatalogueEntry ToEntry(RetentionSchedule e) => new()
    {
        Id = e.Id, Name = e.Name, IsActive = e.IsActive, RowVersion = Version(e), RetentionPeriodDays = e.RetentionPeriodDays,
        TriggerEvent = e.TriggerEvent, DisposalAction = e.DisposalAction.ToString(), LegalBasis = e.LegalBasis,
    };

    private static CatalogueEntry ToEntry(GlossaryTerm e) => new()
    {
        Id = e.Id, Name = e.Name, Description = e.Definition, IsActive = e.IsActive, RowVersion = Version(e), Synonyms = e.Synonyms,
    };
}
