using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using Shouldly;

namespace DataDictionary.Application.Tests;

public class CatalogueServiceTests
{
    private sealed class FakeUser(params string[] roles) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public string? UserId => "u1";

        public string? DisplayName => "User";

        public IReadOnlyCollection<string> Roles => roles;
    }

    private sealed class RecordingStore : ICatalogueStore
    {
        public int Calls { get; private set; }

        public Task<PagedResult<CatalogueEntry>> ListAsync(CatalogueKind kind, PagedQuery query, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new PagedResult<CatalogueEntry>([], 0));
        }

        public Task<CatalogueEntry?> GetAsync(CatalogueKind kind, Guid id, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<CatalogueEntry?>(null);
        }

        public Task<CatalogueEntry> SaveAsync(CatalogueKind kind, CatalogueEntry entry, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(entry);
        }

        public Task DeleteAsync(CatalogueKind kind, Guid id, string? rowVersion, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<LookupItem>> LookupAsync(CatalogueKind kind, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<LookupItem>>([]);
        }
    }

    [Theory]
    [InlineData("Reader", CatalogueKind.Classification, false)]
    [InlineData("Steward", CatalogueKind.Classification, false)]
    [InlineData("Approver", CatalogueKind.Retention, false)]
    [InlineData("Admin", CatalogueKind.Classification, true)]
    [InlineData("Admin", CatalogueKind.DataType, true)]
    [InlineData("Steward", CatalogueKind.Glossary, true)]
    [InlineData("Steward", CatalogueKind.Domain, true)]
    [InlineData("Steward", CatalogueKind.DataType, false)]
    [InlineData("Integration", CatalogueKind.Glossary, false)]
    public void IT_SEC_01_Catalogue_write_permissions_follow_the_matrix(string role, CatalogueKind kind, bool allowed)
    {
        new CatalogueService(new RecordingStore(), new FakeUser(role)).CanWrite(kind).ShouldBe(allowed);
    }

    [Theory]
    [InlineData("Integration")]
    public async Task IT_SEC_01_Callers_without_a_reading_role_are_denied_and_the_store_is_never_reached(string role)
    {
        var store = new RecordingStore();
        var service = new CatalogueService(store, new FakeUser(role));

        await Should.ThrowAsync<ForbiddenException>(() => service.ListAsync(CatalogueKind.Platform, new PagedQuery(null, null, false, 0, 10)));
        store.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task IT_SEC_03_A_principal_with_no_role_gets_nothing()
    {
        var store = new RecordingStore();
        var service = new CatalogueService(store, new FakeUser());

        await Should.ThrowAsync<ForbiddenException>(() => service.GetAsync(CatalogueKind.Glossary, Guid.NewGuid()));
        await Should.ThrowAsync<ForbiddenException>(() => service.SaveAsync(CatalogueKind.Glossary, new CatalogueEntry()));
        store.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task A_reader_cannot_save_or_delete()
    {
        var store = new RecordingStore();
        var service = new CatalogueService(store, new FakeUser("Reader"));

        await Should.ThrowAsync<ForbiddenException>(() => service.SaveAsync(CatalogueKind.Platform, new CatalogueEntry()));
        await Should.ThrowAsync<ForbiddenException>(() => service.DeleteAsync(CatalogueKind.Platform, Guid.NewGuid(), "x"));
        store.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_entry_is_reported_as_not_found()
    {
        var service = new CatalogueService(new RecordingStore(), new FakeUser("Reader"));

        await Should.ThrowAsync<NotFoundException>(() => service.GetAsync(CatalogueKind.Platform, Guid.NewGuid()));
    }

    [Fact]
    public void Slugs_round_trip_and_unknown_slugs_are_rejected()
    {
        foreach (var kind in Enum.GetValues<CatalogueKind>())
        {
            CatalogueKinds.TryParse(CatalogueKinds.Slug(kind), out var parsed).ShouldBeTrue();
            parsed.ShouldBe(kind);
        }

        CatalogueKinds.TryParse("nonsense", out _).ShouldBeFalse();
        CatalogueKinds.TryParse(null, out _).ShouldBeFalse();
    }

    [Fact]
    public void Paging_limits_are_clamped()
    {
        new PagedQuery(null, null, false, -5, 100000).SafeSkip.ShouldBe(0);
        new PagedQuery(null, null, false, 0, 100000).SafeTake.ShouldBe(PagedQuery.MaxTake);
        new PagedQuery(null, null, false, 0, 0).SafeTake.ShouldBe(1);
    }
}
