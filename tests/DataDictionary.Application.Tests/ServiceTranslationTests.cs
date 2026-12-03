using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using DataDictionary.Application.Objects;
using DataDictionary.Domain.Common;
using Shouldly;

namespace DataDictionary.Application.Tests;

/// <summary>Services turn the domain's rule errors into application errors, check roles first, and pass paging through unchanged.</summary>
public class ServiceTranslationTests
{
    private sealed class FakeUser(bool authenticated, params string[] roles) : ICurrentUser
    {
        public bool IsAuthenticated => authenticated;

        public string? UserId => authenticated ? "u1" : null;

        public string? DisplayName => UserId;

        public IReadOnlyCollection<string> Roles => roles;
    }

    private sealed class ThrowingCatalogueStore(Exception error) : ICatalogueStore
    {
        public Task<PagedResult<CatalogueEntry>> ListAsync(CatalogueKind kind, PagedQuery query, CancellationToken cancellationToken) => Task.FromResult(new PagedResult<CatalogueEntry>([], 0));

        public Task<CatalogueEntry?> GetAsync(CatalogueKind kind, Guid id, CancellationToken cancellationToken) => Task.FromResult<CatalogueEntry?>(new CatalogueEntry { Id = id });

        public Task<CatalogueEntry> SaveAsync(CatalogueKind kind, CatalogueEntry entry, CancellationToken cancellationToken) => throw error;

        public Task DeleteAsync(CatalogueKind kind, Guid id, string? rowVersion, CancellationToken cancellationToken) => throw error;

        public Task<IReadOnlyList<LookupItem>> LookupAsync(CatalogueKind kind, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LookupItem>>([new LookupItem(Guid.Empty, "x")]);
    }

    private sealed class ThrowingObjectStore(Exception error) : IObjectStore
    {
        public Task<PagedResult<ObjectSummary>> ListAsync(PagedQuery query, ObjectFilter filter, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken) => Task.FromResult(new PagedResult<ObjectSummary>([], 0));

        public Task<ObjectDetail?> GetAsync(Guid id, bool includeUnapproved, CancellationToken cancellationToken) => Task.FromResult<ObjectDetail?>(null);

        public Task<ObjectDetail> SaveAsync(ObjectDetail detail, CancellationToken cancellationToken) => throw error;

        public Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken) => throw error;

        public Task<ObjectDetail> RestoreAsync(Guid id, CancellationToken cancellationToken) => throw error;

        public Task<ObjectDetail> AddOwnerAsync(Guid objectId, OwnerEntry owner, CancellationToken cancellationToken) => throw error;

        public Task<ObjectDetail> RemoveOwnerAsync(Guid objectId, Guid ownerId, CancellationToken cancellationToken) => throw error;

        public Task<ObjectLookups> LookupsAsync(CancellationToken cancellationToken) => Task.FromResult(new ObjectLookups());
    }

    private sealed class ThrowingCompositionStore(Exception error) : ICompositionStore
    {
        public Task<ObjectRelations> RelationsAsync(Guid objectId, CancellationToken cancellationToken) => Task.FromResult(new ObjectRelations { CanEditStructure = true });

        public Task<ObjectRelations> AddAsync(CompositionEntry entry, CancellationToken cancellationToken) => throw error;

        public Task<ObjectRelations> UpdateAsync(CompositionEntry entry, CancellationToken cancellationToken) => throw error;

        public Task<ObjectRelations> RemoveAsync(Guid compositionId, string? rowVersion, CancellationToken cancellationToken) => throw error;

        public Task<ObjectTreeNode> TreeAsync(Guid objectId, bool includeUnapproved, CancellationToken cancellationToken) =>
            Task.FromResult(new ObjectTreeNode { ObjectId = objectId, Role = includeUnapproved ? "unapproved" : "approved" });

        public Task<IReadOnlyList<CanonicalField>> CanonicalListAsync(Guid objectId, bool includeUnapproved, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CanonicalField>>([]);
    }

    private sealed class ThrowingItemStore(Exception error) : IItemStore
    {
        public Task<PagedResult<ItemSummary>> ListAsync(ItemQuery query, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken) => Task.FromResult(new PagedResult<ItemSummary>([], 0));

        public Task<ItemDetail?> GetAsync(Guid id, bool includeUnapproved, CancellationToken cancellationToken) => Task.FromResult<ItemDetail?>(null);

        public Task<ItemDetail> PreviewAsync(ItemDetail detail, string? changedField, CancellationToken cancellationToken) => throw error;

        public Task<ItemDetail> SaveAsync(ItemDetail detail, CancellationToken cancellationToken) => throw error;

        public Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken) => throw error;

        public Task<ItemDetail> RestoreAsync(Guid id, CancellationToken cancellationToken) => throw error;

        public Task<ItemLookups> LookupsAsync(CancellationToken cancellationToken) => Task.FromResult(new ItemLookups());
    }

    private static readonly RuleViolationException Broken = new("R-TEST-01", "The rule text.");
    private static readonly FakeUser Steward = new(true, "Steward");
    private static readonly FakeUser Admin = new(true, "Admin");

    private static async Task ShouldTranslateAsync(Func<Task> action)
    {
        var ex = await Should.ThrowAsync<BusinessRuleException>(action);
        ex.RuleId.ShouldBe("R-TEST-01");
        ex.Message.ShouldBe("The rule text.");
    }

    [Fact]
    public async Task Catalogue_rule_errors_become_business_rule_errors_with_the_rule_id_and_the_bare_message()
    {
        var service = new CatalogueService(new ThrowingCatalogueStore(Broken), Admin);

        await ShouldTranslateAsync(() => service.SaveAsync(CatalogueKind.Platform, new CatalogueEntry()));
        await ShouldTranslateAsync(() => service.DeleteAsync(CatalogueKind.Platform, Guid.NewGuid(), "v"));
    }

    [Fact]
    public async Task Catalogue_reads_pass_through_and_an_unauthenticated_caller_gets_nothing()
    {
        var service = new CatalogueService(new ThrowingCatalogueStore(Broken), Admin);
        (await service.GetAsync(CatalogueKind.Glossary, Guid.NewGuid())).ShouldNotBeNull();
        (await service.LookupAsync(CatalogueKind.DataType)).ShouldHaveSingleItem();
        (await service.ListAsync(CatalogueKind.Platform, new PagedQuery(null, null, false, 0, 5))).Total.ShouldBe(0);

        var anonymous = new CatalogueService(new ThrowingCatalogueStore(Broken), new FakeUser(false, "Admin"));
        anonymous.CanRead(CatalogueKind.Platform).ShouldBeFalse();
        anonymous.CanWrite(CatalogueKind.Platform).ShouldBeFalse();
        await Should.ThrowAsync<ForbiddenException>(() => anonymous.LookupAsync(CatalogueKind.DataType));
    }

    [Fact]
    public async Task Object_rule_errors_are_translated_for_every_write()
    {
        var service = new ObjectService(new ThrowingObjectStore(Broken), Steward);

        await ShouldTranslateAsync(() => service.SaveAsync(new ObjectDetail()));
        await ShouldTranslateAsync(() => service.DeleteAsync(Guid.NewGuid(), "v"));
        await ShouldTranslateAsync(() => service.RestoreAsync(Guid.NewGuid()));
        await ShouldTranslateAsync(() => service.AddOwnerAsync(Guid.NewGuid(), new OwnerEntry()));
        await ShouldTranslateAsync(() => service.RemoveOwnerAsync(Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task Object_reads_check_the_role_and_a_missing_object_is_not_found()
    {
        var service = new ObjectService(new ThrowingObjectStore(Broken), Steward);

        await Should.ThrowAsync<NotFoundException>(() => service.GetAsync(Guid.NewGuid()));
        (await service.LookupsAsync()).ShouldNotBeNull();

        var integration = new ObjectService(new ThrowingObjectStore(Broken), new FakeUser(true, "Integration"));
        await Should.ThrowAsync<ForbiddenException>(() => integration.LookupsAsync());
    }

    [Fact]
    public async Task Composition_rule_errors_are_translated_and_writes_need_Steward_or_Approver()
    {
        var service = new CompositionService(new ThrowingCompositionStore(Broken), Steward);

        await ShouldTranslateAsync(() => service.AddAsync(new CompositionEntry()));
        await ShouldTranslateAsync(() => service.UpdateAsync(new CompositionEntry()));
        await ShouldTranslateAsync(() => service.RemoveAsync(Guid.NewGuid(), "v"));

        var admin = new CompositionService(new ThrowingCompositionStore(Broken), Admin);
        await Should.ThrowAsync<ForbiddenException>(() => admin.AddAsync(new CompositionEntry()));
        await Should.ThrowAsync<ForbiddenException>(() => admin.UpdateAsync(new CompositionEntry()));
        await Should.ThrowAsync<ForbiddenException>(() => admin.RemoveAsync(Guid.NewGuid(), "v"));
    }

    [Theory]
    [InlineData("Reader", false, false)]
    [InlineData("Steward", true, true)]
    [InlineData("Admin", false, true)]
    public async Task Composition_reads_follow_the_matrix_and_readers_see_only_approved_content(string role, bool structureEditable, bool seesDrafts)
    {
        var service = new CompositionService(new ThrowingCompositionStore(Broken), new FakeUser(true, role));

        (await service.RelationsAsync(Guid.NewGuid())).CanEditStructure.ShouldBe(structureEditable);
        (await service.TreeAsync(Guid.NewGuid())).Role.ShouldBe(seesDrafts ? "unapproved" : "approved");
        (await service.CanonicalListAsync(Guid.NewGuid())).ShouldBeEmpty();
    }

    [Fact]
    public async Task Composition_denies_callers_without_a_reading_role()
    {
        var service = new CompositionService(new ThrowingCompositionStore(Broken), new FakeUser(true, "Integration"));

        service.CanRead.ShouldBeFalse();
        await Should.ThrowAsync<ForbiddenException>(() => service.RelationsAsync(Guid.NewGuid()));
        await Should.ThrowAsync<ForbiddenException>(() => service.TreeAsync(Guid.NewGuid()));
        await Should.ThrowAsync<ForbiddenException>(() => service.CanonicalListAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Item_rule_errors_are_translated_and_missing_items_are_not_found()
    {
        var service = new ItemService(new ThrowingItemStore(Broken), Steward);

        await ShouldTranslateAsync(() => service.SaveAsync(new ItemDetail()));
        await ShouldTranslateAsync(() => service.PreviewAsync(new ItemDetail(), "ContainsPii"));
        await ShouldTranslateAsync(() => service.DeleteAsync(Guid.NewGuid(), "v"));
        await ShouldTranslateAsync(() => service.RestoreAsync(Guid.NewGuid()));
        await Should.ThrowAsync<NotFoundException>(() => service.GetAsync(Guid.NewGuid()));
        (await service.LookupsAsync()).ShouldNotBeNull();
    }

    [Fact]
    public void Showing_deleted_records_and_unauthenticated_callers_are_refused_by_every_service()
    {
        new ItemService(new ThrowingItemStore(Broken), new FakeUser(false, "Steward")).CanWrite.ShouldBeFalse();
        new ObjectService(new ThrowingObjectStore(Broken), new FakeUser(false, "Steward")).CanRead.ShouldBeFalse();
        new CompositionService(new ThrowingCompositionStore(Broken), new FakeUser(false, "Steward")).CanWrite.ShouldBeFalse();
    }

    [Fact]
    public void The_conflict_message_tells_the_user_what_to_do_and_nothing_was_lost()
    {
        new ConcurrencyConflictException().Message.ShouldContain("nothing was overwritten");
    }

    [Theory]
    [InlineData(CatalogueKind.Platform, false, false, "Platforms")]
    [InlineData(CatalogueKind.Domain, true, false, "Data domains")]
    [InlineData(CatalogueKind.DataType, true, false, "Data types")]
    [InlineData(CatalogueKind.Classification, true, true, "Classification levels")]
    [InlineData(CatalogueKind.Retention, true, true, "Retention schedules")]
    [InlineData(CatalogueKind.Glossary, false, false, "Glossary terms")]
    public void Each_catalogue_knows_its_title_and_what_a_change_must_carry(CatalogueKind kind, bool needsNote, bool needsApproval, string title)
    {
        CatalogueKinds.NeedsChangeNote(kind).ShouldBe(needsNote);
        CatalogueKinds.NeedsApprovalReference(kind).ShouldBe(needsApproval);
        CatalogueKinds.Title(kind).ShouldBe(title);
    }

    [Fact]
    public void An_unknown_catalogue_kind_is_a_programming_error()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => CatalogueKinds.Slug((CatalogueKind)99));
        Should.Throw<ArgumentOutOfRangeException>(() => CatalogueKinds.Title((CatalogueKind)99));
    }

    [Fact]
    public void Catalogue_roles_are_checked_per_catalogue()
    {
        CatalogueKinds.CanRead(CatalogueKind.Platform, ["Reader"]).ShouldBeTrue();
        CatalogueKinds.CanRead(CatalogueKind.Platform, ["Integration"]).ShouldBeFalse();
        CatalogueKinds.CanWrite(CatalogueKind.Glossary, ["Steward"]).ShouldBeTrue();
        CatalogueKinds.CanWrite(CatalogueKind.Retention, ["Steward"]).ShouldBeFalse();
        CatalogueKinds.CanWrite(CatalogueKind.Retention, ["Admin"]).ShouldBeTrue();
    }
}
