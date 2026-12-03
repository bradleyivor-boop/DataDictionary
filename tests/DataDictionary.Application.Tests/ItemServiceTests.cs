using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using Shouldly;

namespace DataDictionary.Application.Tests;

public class ItemServiceTests
{
    private sealed class FakeUser(params string[] roles) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public string? UserId => "u1";

        public string? DisplayName => "User";

        public IReadOnlyCollection<string> Roles => roles;
    }

    private sealed class FakeStore : IItemStore
    {
        public int Calls { get; private set; }

        public bool? LastIncludeUnapproved { get; private set; }

        public Task<PagedResult<ItemSummary>> ListAsync(ItemQuery query, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken)
        {
            Calls++;
            LastIncludeUnapproved = includeUnapproved;
            return Task.FromResult(new PagedResult<ItemSummary>([], 0));
        }

        public Task<ItemDetail?> GetAsync(Guid id, bool includeUnapproved, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<ItemDetail?>(new ItemDetail { Id = id, IsEditable = true, CanDelete = true });
        }

        public Task<ItemDetail> PreviewAsync(ItemDetail detail, string? changedField, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(detail);
        }

        public Task<ItemDetail> SaveAsync(ItemDetail detail, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(detail);
        }

        public Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }

        public Task<ItemDetail> RestoreAsync(Guid id, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ItemDetail());
        }

        public Task<ItemLookups> LookupsAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ItemLookups());
        }
    }

    [Theory]
    [InlineData("Reader", true, false)]
    [InlineData("Steward", true, true)]
    [InlineData("Approver", true, true)]
    [InlineData("Admin", true, false)]
    [InlineData("Integration", false, false)]
    public void IT_SEC_01_Item_permissions_follow_the_matrix(string role, bool canRead, bool canWrite)
    {
        var service = new ItemService(new FakeStore(), new FakeUser(role));

        service.CanRead.ShouldBe(canRead);
        service.CanWrite.ShouldBe(canWrite);
    }

    [Theory]
    [InlineData("Reader", false)]
    [InlineData("Steward", true)]
    public async Task Only_Steward_Approver_and_Admin_see_unapproved_items(string role, bool expected)
    {
        var store = new FakeStore();

        await new ItemService(store, new FakeUser(role)).ListAsync(new ItemQuery(null, new PagedQuery(null, null, false, 0, 10)));

        store.LastIncludeUnapproved.ShouldBe(expected);
    }

    [Theory]
    [InlineData("Reader")]
    [InlineData("Admin")]
    [InlineData("Integration")]
    public async Task IT_SEC_01_Callers_who_cannot_write_are_denied_before_the_store_is_reached(string role)
    {
        var store = new FakeStore();
        var service = new ItemService(store, new FakeUser(role));

        await Should.ThrowAsync<ForbiddenException>(() => service.SaveAsync(new ItemDetail()));
        await Should.ThrowAsync<ForbiddenException>(() => service.PreviewAsync(new ItemDetail()));
        await Should.ThrowAsync<ForbiddenException>(() => service.DeleteAsync(Guid.NewGuid(), "x"));
        await Should.ThrowAsync<ForbiddenException>(() => service.RestoreAsync(Guid.NewGuid()));
        store.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task IT_SEC_03_A_principal_with_no_role_gets_nothing()
    {
        var store = new FakeStore();
        var service = new ItemService(store, new FakeUser());

        await Should.ThrowAsync<ForbiddenException>(() => service.ListAsync(new ItemQuery(null, new PagedQuery(null, null, false, 0, 10))));
        await Should.ThrowAsync<ForbiddenException>(() => service.GetAsync(Guid.NewGuid()));
        await Should.ThrowAsync<ForbiddenException>(() => service.LookupsAsync());
        store.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task A_reader_sees_a_read_only_form_and_a_steward_an_editable_one()
    {
        var reader = await new ItemService(new FakeStore(), new FakeUser("Reader")).GetAsync(Guid.NewGuid());
        reader.IsEditable.ShouldBeFalse();
        reader.CanDelete.ShouldBeFalse();

        var steward = await new ItemService(new FakeStore(), new FakeUser("Steward")).GetAsync(Guid.NewGuid());
        steward.IsEditable.ShouldBeTrue();
        steward.CanDelete.ShouldBeTrue();
    }
}
