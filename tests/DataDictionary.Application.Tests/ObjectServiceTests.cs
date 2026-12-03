using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Objects;
using Shouldly;

namespace DataDictionary.Application.Tests;

public class ObjectServiceTests
{
    private sealed class FakeUser(params string[] roles) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public string? UserId => "u1";

        public string? DisplayName => "User";

        public IReadOnlyCollection<string> Roles => roles;
    }

    private sealed class FakeStore : IObjectStore
    {
        public int Calls { get; private set; }

        public bool? LastIncludeUnapproved { get; private set; }

        public bool? LastIncludeDeleted { get; private set; }

        public Task<PagedResult<ObjectSummary>> ListAsync(PagedQuery query, ObjectFilter filter, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken)
        {
            Calls++;
            LastIncludeUnapproved = includeUnapproved;
            LastIncludeDeleted = includeDeleted;
            return Task.FromResult(new PagedResult<ObjectSummary>([], 0));
        }

        public Task<ObjectDetail?> GetAsync(Guid id, bool includeUnapproved, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<ObjectDetail?>(new ObjectDetail { Id = id, IsEditable = true, CanDelete = true });
        }

        public Task<ObjectDetail> SaveAsync(ObjectDetail detail, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(detail);
        }

        public Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }

        public Task<ObjectDetail> RestoreAsync(Guid id, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ObjectDetail());
        }

        public Task<ObjectDetail> AddOwnerAsync(Guid objectId, OwnerEntry owner, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ObjectDetail());
        }

        public Task<ObjectDetail> RemoveOwnerAsync(Guid objectId, Guid ownerId, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ObjectDetail());
        }

        public Task<ObjectLookups> LookupsAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ObjectLookups());
        }
    }

    [Theory]
    [InlineData("Reader", true, false)]
    [InlineData("Steward", true, true)]
    [InlineData("Approver", true, true)]
    [InlineData("Admin", true, false)]
    [InlineData("Integration", false, false)]
    public void IT_SEC_01_Object_permissions_follow_the_matrix(string role, bool canRead, bool canWrite)
    {
        var service = new ObjectService(new FakeStore(), new FakeUser(role));

        service.CanRead.ShouldBe(canRead);
        service.CanWrite.ShouldBe(canWrite);
    }

    [Theory]
    [InlineData("Reader", false)]
    [InlineData("Steward", true)]
    [InlineData("Admin", true)]
    public async Task Only_Steward_Approver_and_Admin_see_unapproved_content(string role, bool expected)
    {
        var store = new FakeStore();

        await new ObjectService(store, new FakeUser(role)).ListAsync(new PagedQuery(null, null, false, 0, 10));

        store.LastIncludeUnapproved.ShouldBe(expected);
    }

    [Fact]
    public async Task Showing_deleted_objects_is_a_writer_only_option()
    {
        var store = new FakeStore();

        await new ObjectService(store, new FakeUser("Reader")).ListAsync(new PagedQuery(null, null, false, 0, 10), includeDeleted: true);
        store.LastIncludeDeleted.ShouldBe(false);

        await new ObjectService(store, new FakeUser("Steward")).ListAsync(new PagedQuery(null, null, false, 0, 10), includeDeleted: true);
        store.LastIncludeDeleted.ShouldBe(true);
    }

    [Theory]
    [InlineData("Reader")]
    [InlineData("Admin")]
    [InlineData("Integration")]
    public async Task IT_SEC_01_Callers_who_cannot_write_are_denied_before_the_store_is_reached(string role)
    {
        var store = new FakeStore();
        var service = new ObjectService(store, new FakeUser(role));

        await Should.ThrowAsync<ForbiddenException>(() => service.SaveAsync(new ObjectDetail()));
        await Should.ThrowAsync<ForbiddenException>(() => service.DeleteAsync(Guid.NewGuid(), "x"));
        await Should.ThrowAsync<ForbiddenException>(() => service.RestoreAsync(Guid.NewGuid()));
        await Should.ThrowAsync<ForbiddenException>(() => service.AddOwnerAsync(Guid.NewGuid(), new OwnerEntry()));
        await Should.ThrowAsync<ForbiddenException>(() => service.RemoveOwnerAsync(Guid.NewGuid(), Guid.NewGuid()));
        store.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task IT_SEC_03_A_principal_with_no_role_gets_nothing()
    {
        var store = new FakeStore();
        var service = new ObjectService(store, new FakeUser());

        await Should.ThrowAsync<ForbiddenException>(() => service.ListAsync(new PagedQuery(null, null, false, 0, 10)));
        await Should.ThrowAsync<ForbiddenException>(() => service.GetAsync(Guid.NewGuid()));
        store.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task A_reader_sees_a_read_only_form()
    {
        var detail = await new ObjectService(new FakeStore(), new FakeUser("Reader")).GetAsync(Guid.NewGuid());

        detail.IsEditable.ShouldBeFalse();
        detail.CanDelete.ShouldBeFalse();
    }

    [Fact]
    public async Task A_steward_gets_an_editable_form()
    {
        var detail = await new ObjectService(new FakeStore(), new FakeUser("Steward")).GetAsync(Guid.NewGuid());

        detail.IsEditable.ShouldBeTrue();
        detail.CanDelete.ShouldBeTrue();
    }
}
