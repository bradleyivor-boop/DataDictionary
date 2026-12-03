using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Objects;
using DataDictionary.Domain.Catalogues;
using DataDictionary.Domain.Common;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class ObjectStoreTests(LocalDbFixture fixture) : IAsyncLifetime
{
    private static readonly PagedQuery All = new(null, null, false, 0, 100);

    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<T> WithStoreAsync<T>(Func<ObjectStore, Task<T>> action)
    {
        await using var db = fixture.CreateContext();
        return await action(new ObjectStore(db));
    }

    private Task<ObjectDetail> SaveAsync(ObjectDetail detail) => WithStoreAsync(s => s.SaveAsync(detail, CancellationToken.None));

    private static ObjectDetail New(string name, string type = "MasterData") => new() { Name = name, ObjectType = type, BusinessDefinition = "Def" };

    [Fact]
    public async Task IT_API_01_An_object_is_created_as_revision_1_Draft_and_can_be_edited_while_Draft()
    {
        var created = await SaveAsync(New("  Customer "));

        created.Name.ShouldBe("Customer");
        created.RevisionNumber.ShouldBe(1);
        created.RevisionState.ShouldBe("Draft");
        created.IsEditable.ShouldBeTrue();
        created.CanDelete.ShouldBeTrue();
        created.Warnings.ShouldContain(w => w.Contains("Owner"));

        created.BusinessDefinition = "Changed";
        created.ObjectType = "Canonical";
        var updated = await SaveAsync(created);
        updated.BusinessDefinition.ShouldBe("Changed");
        updated.ObjectType.ShouldBe("Canonical");
        updated.RowVersion.ShouldNotBe(created.RowVersion);
    }

    [Fact]
    public async Task AC_P1_07_Editing_only_the_content_still_makes_a_stale_second_save_fail()
    {
        var created = await SaveAsync(New("Order"));
        var mine = await WithStoreAsync(s => s.GetAsync(created.Id, true, CancellationToken.None));
        var theirs = await WithStoreAsync(s => s.GetAsync(created.Id, true, CancellationToken.None));

        mine!.BusinessDefinition = "mine";
        await SaveAsync(mine);

        theirs!.BusinessDefinition = "theirs";
        await Should.ThrowAsync<ConcurrencyConflictException>(() => SaveAsync(theirs));
        (await WithStoreAsync(s => s.GetAsync(created.Id, true, CancellationToken.None)))!.BusinessDefinition.ShouldBe("mine");
    }

    [Fact]
    public async Task UT_OBJ_01_Duplicate_names_are_a_rule_violation_and_rename_works_through_save()
    {
        await SaveAsync(New("Customer"));

        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(New("customer")))).RuleId.ShouldBe("R-OBJ-01");

        var other = await SaveAsync(New("Order"));
        other.Name = "Purchase order";
        (await SaveAsync(other)).Name.ShouldBe("Purchase order");
    }

    [Fact]
    public async Task UT_OBJ_02_03_Invalid_type_inactive_retention_and_review_frequency_are_refused()
    {
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(New("A", "Nonsense")))).RuleId.ShouldBe("R-OBJ-02");

        var badReview = New("B");
        badReview.ReviewFrequencyMonths = 61;
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(badReview))).RuleId.ShouldBe("R-OBJ-03");

        Guid inactive;
        await using (var db = fixture.CreateContext())
        {
            var schedule = RetentionSchedule.Create("Old", 10, null, DisposalAction.Delete, null, new CatalogueChange("n", "a"));
            schedule.Update("Old", 10, null, DisposalAction.Delete, null, false, new CatalogueChange("n", "a"));
            db.RetentionSchedules.Add(schedule);
            await db.SaveChangesAsync();
            inactive = schedule.Id;
        }

        var retention = New("C");
        retention.RetentionScheduleId = inactive;
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(retention))).RuleId.ShouldBe("R-OBJ-03");
    }

    [Fact]
    public async Task UT_OWN_01_02_Owners_can_be_added_and_removed_with_the_rules_applied()
    {
        var obj = await SaveAsync(New("Customer"));

        var withOwner = await WithStoreAsync(s => s.AddOwnerAsync(obj.Id,
            new OwnerEntry { Role = "Owner", PrincipalType = "User", PrincipalId = "oid-1", DisplayName = "Ada" }, CancellationToken.None));
        withOwner.Owners.ShouldHaveSingleItem().DisplayName.ShouldBe("Ada");
        withOwner.Warnings.ShouldNotContain(w => w.Contains("Owner before"));
        withOwner.Warnings.ShouldContain(w => w.Contains("Steward"));

        (await Should.ThrowAsync<RuleViolationException>(() => WithStoreAsync(s => s.AddOwnerAsync(obj.Id,
            new OwnerEntry { Role = "Owner", PrincipalType = "User", PrincipalId = "OID-1" }, CancellationToken.None)))).RuleId.ShouldBe("R-OWN-02");
        (await Should.ThrowAsync<RuleViolationException>(() => WithStoreAsync(s => s.AddOwnerAsync(obj.Id,
            new OwnerEntry { Role = "Steward", PrincipalType = "External", DisplayName = "Vendor" }, CancellationToken.None)))).RuleId.ShouldBe("R-OWN-02");

        var removed = await WithStoreAsync(s => s.RemoveOwnerAsync(obj.Id, withOwner.Owners[0].Id, CancellationToken.None));
        removed.Owners.ShouldBeEmpty();

        // The same person can be added again after removal, because the removed row is soft-deleted.
        (await WithStoreAsync(s => s.AddOwnerAsync(obj.Id,
            new OwnerEntry { Role = "Owner", PrincipalType = "User", PrincipalId = "oid-1", DisplayName = "Ada" }, CancellationToken.None)))
            .Owners.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AC_P1_11_Deleting_a_never_approved_object_hides_it_and_restoring_brings_back_its_owners_but_re_checks_the_name()
    {
        var obj = await SaveAsync(New("Customer"));
        await WithStoreAsync(s => s.AddOwnerAsync(obj.Id, new OwnerEntry { PrincipalId = "oid-1", DisplayName = "Ada" }, CancellationToken.None));
        var current = (await WithStoreAsync(s => s.GetAsync(obj.Id, true, CancellationToken.None)))!;

        await WithStoreAsync(async s =>
        {
            await s.DeleteAsync(obj.Id, current.RowVersion, CancellationToken.None);
            return 0;
        });
        (await WithStoreAsync(s => s.ListAsync(All, ObjectFilter.None, true, false, CancellationToken.None))).Total.ShouldBe(0);
        (await WithStoreAsync(s => s.ListAsync(All, ObjectFilter.None, true, true, CancellationToken.None))).Items.ShouldHaveSingleItem().IsDeleted.ShouldBeTrue();

        var restored = await WithStoreAsync(s => s.RestoreAsync(obj.Id, CancellationToken.None));
        restored.Owners.ShouldHaveSingleItem();
        restored.RevisionState.ShouldBe("Draft");

        await WithStoreAsync(async s =>
        {
            await s.DeleteAsync(obj.Id, restored.RowVersion, CancellationToken.None);
            return 0;
        });
        await SaveAsync(New("Customer"));
        (await Should.ThrowAsync<RuleViolationException>(() => WithStoreAsync(s => s.RestoreAsync(obj.Id, CancellationToken.None))))
            .RuleId.ShouldBe("R-OBJ-01");
    }

    [Fact]
    public async Task UT_OBJ_04_A_second_revision_makes_the_object_undeletable()
    {
        var obj = await SaveAsync(New("Customer"));
        await using (var db = fixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync("UPDATE DictionaryObjectRevisions SET State = 'Approved'");
        }

        var detail = (await WithStoreAsync(s => s.GetAsync(obj.Id, true, CancellationToken.None)))!;
        detail.CanDelete.ShouldBeFalse();
        detail.IsEditable.ShouldBeFalse();
        (await Should.ThrowAsync<RuleViolationException>(() => WithStoreAsync(async s =>
        {
            await s.DeleteAsync(obj.Id, detail.RowVersion, CancellationToken.None);
            return 0;
        }))).RuleId.ShouldBe("R-OBJ-04");
        (await Should.ThrowAsync<RuleViolationException>(() => SaveAsync(detail))).RuleId.ShouldBe("R-ITEM-17");
    }

    [Fact]
    public async Task IT_SEC_Readers_see_only_approved_content_and_stewards_see_drafts()
    {
        var draft = await SaveAsync(New("Draft only"));
        var approved = await SaveAsync(New("Approved one"));
        await using (var db = fixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync("UPDATE DictionaryObjectRevisions SET State = 'Approved' WHERE ObjectId = {0}", approved.Id);
        }

        (await WithStoreAsync(s => s.ListAsync(All, ObjectFilter.None, true, false, CancellationToken.None))).Total.ShouldBe(2);
        var readerList = await WithStoreAsync(s => s.ListAsync(All, ObjectFilter.None, false, false, CancellationToken.None));
        readerList.Items.Select(i => i.Name).ShouldBe(["Approved one"]);

        (await WithStoreAsync(s => s.GetAsync(draft.Id, false, CancellationToken.None))).ShouldBeNull();
        (await WithStoreAsync(s => s.GetAsync(approved.Id, false, CancellationToken.None)))!.RevisionState.ShouldBe("Approved");
    }

    [Fact]
    public async Task AC_P1_02_List_searches_sorts_pages_and_shows_domain_and_owner_count()
    {
        Guid domainId;
        await using (var db = fixture.CreateContext())
        {
            var domain = DataDomain.Create(null, "Finance", null, new CatalogueChange("n"), []);
            db.DataDomains.Add(domain);
            await db.SaveChangesAsync();
            domainId = domain.Id;
        }

        for (var i = 1; i <= 12; i++)
        {
            var detail = New($"Object {i:00}");
            detail.DomainId = i == 1 ? domainId : null;
            await SaveAsync(detail);
        }

        var page = await WithStoreAsync(s => s.ListAsync(new PagedQuery(null, null, false, 10, 10), ObjectFilter.None, true, false, CancellationToken.None));
        page.Total.ShouldBe(12);
        page.Items.Select(i => i.Name).ShouldBe(["Object 11", "Object 12"]);

        var first = (await WithStoreAsync(s => s.ListAsync(new PagedQuery("object 01", null, false, 0, 10), ObjectFilter.None, true, false, CancellationToken.None))).Items.Single();
        first.DomainName.ShouldBe("Finance");
        first.ObjectType.ShouldBe("MasterData");
        first.RevisionState.ShouldBe("Draft");

        (await WithStoreAsync(s => s.ListAsync(new PagedQuery(null, "Name", true, 0, 1), ObjectFilter.None, true, false, CancellationToken.None))).Items.Single().Name.ShouldBe("Object 12");
        (await WithStoreAsync(s => s.ListAsync(new PagedQuery(null, "x; DROP", false, 0, 1), ObjectFilter.None, true, false, CancellationToken.None))).Items.Single().Name.ShouldBe("Object 01");
    }

    [Fact]
    public async Task A_domain_or_retention_schedule_in_use_by_an_object_cannot_be_deleted()
    {
        Guid domainId;
        await using (var db = fixture.CreateContext())
        {
            var domain = DataDomain.Create(null, "Finance", null, new CatalogueChange("n"), []);
            db.DataDomains.Add(domain);
            await db.SaveChangesAsync();
            domainId = domain.Id;
        }

        var detail = New("Invoice");
        detail.DomainId = domainId;
        await SaveAsync(detail);

        await using var db2 = fixture.CreateContext();
        var domainEntry = (await new CatalogueStore(db2).GetAsync(CatalogueKind.Domain, domainId, CancellationToken.None))!;
        var ex = await Should.ThrowAsync<RuleViolationException>(() =>
            new CatalogueStore(db2).DeleteAsync(CatalogueKind.Domain, domainId, domainEntry.RowVersion, CancellationToken.None));
        ex.RuleId.ShouldBe("R-DOM-01");
    }

    [Fact]
    public async Task Lookups_offer_domains_and_only_active_platforms_and_schedules()
    {
        await using (var db = fixture.CreateContext())
        {
            await CatalogueSeeder.SeedAsync(db);
        }

        var lookups = await WithStoreAsync(s => s.LookupsAsync(CancellationToken.None));
        lookups.Platforms.Select(p => p.Name).ShouldBe(["SQL Server"]);
        lookups.RetentionSchedules.Count.ShouldBe(2);
        lookups.Domains.ShouldBeEmpty();
    }
}
