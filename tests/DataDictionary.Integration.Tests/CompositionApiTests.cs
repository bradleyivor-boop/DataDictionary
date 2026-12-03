#if DEBUG
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DataDictionary.Application.Objects;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class CompositionApiTests(LocalDbFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private WebApplicationFactory<Program> Factory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DataDictionary", fixture.ConnectionString);
            builder.UseSetting("Database:MigrateAndSeedOnStart", "false");
        });

    private static async Task<HttpClient> SignedInAsync(WebApplicationFactory<Program> factory, string user)
    {
        var client = factory.CreateClient();
        (await client.GetAsync($"/dev-login/{user}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        return client;
    }

    private static async Task<Guid> NewObjectAsync(HttpClient client, string name) =>
        (await (await client.PostAsJsonAsync("/api/objects", new ObjectDetail { Name = name })).Content.ReadFromJsonAsync<ObjectDetail>())!.Id;

    [Fact]
    public async Task R_SEC_01_Structure_endpoints_need_a_role_and_only_stewards_and_approvers_can_change_it()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var order = await NewObjectAsync(steward, "Order");
        var line = await NewObjectAsync(steward, "Order line");

        using var anonymous = factory.CreateClient();
        (await anonymous.GetAsync($"/api/objects/{order}/relations")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var noRole = await SignedInAsync(factory, "norole");
        (await noRole.GetAsync($"/api/objects/{order}/relations")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        foreach (var user in new[] { "reader", "admin" })
        {
            using var other = await SignedInAsync(factory, user);
            (await other.GetAsync($"/api/objects/{order}/relations")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await other.PostAsJsonAsync($"/api/objects/{order}/contains", new CompositionEntry { ChildObjectId = line, RoleName = "Lines" }))
                .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task IT_API_01_A_link_is_added_listed_changed_and_removed_through_the_api()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var order = await NewObjectAsync(steward, "Order");
        var line = await NewObjectAsync(steward, "Order line");

        var added = await steward.PostAsJsonAsync($"/api/objects/{order}/contains", new CompositionEntry { ChildObjectId = line, RoleName = "Lines", MinOccurs = 1, MaxOccurs = null });
        added.StatusCode.ShouldBe(HttpStatusCode.OK);
        var relations = (await added.Content.ReadFromJsonAsync<ObjectRelations>())!;
        var link = relations.Contains.ShouldHaveSingleItem();
        link.ChildName.ShouldBe("Order line");

        link.RoleName = "Order lines";
        var changed = (await (await steward.PutAsJsonAsync($"/api/objects/{order}/contains/{link.Id}", link)).Content.ReadFromJsonAsync<ObjectRelations>())!;
        changed.Contains.Single().RoleName.ShouldBe("Order lines");

        var usedBy = (await steward.GetFromJsonAsync<ObjectRelations>($"/api/objects/{line}/relations"))!;
        usedBy.UsedBy.ShouldHaveSingleItem().ParentName.ShouldBe("Order");

        var removed = await steward.DeleteAsync($"/api/objects/{order}/contains/{link.Id}?rowVersion={Uri.EscapeDataString(changed.Contains[0].RowVersion!)}");
        removed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await removed.Content.ReadFromJsonAsync<ObjectRelations>())!.Contains.ShouldBeEmpty();
    }

    [Fact]
    public async Task IT_API_04_Cycles_and_duplicate_roles_are_422_with_the_rule_id_and_the_canonical_list_is_served()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var a = await NewObjectAsync(steward, "A");
        var b = await NewObjectAsync(steward, "B");
        (await steward.PostAsJsonAsync($"/api/objects/{a}/contains", new CompositionEntry { ChildObjectId = b, RoleName = "b" })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var cycle = await steward.PostAsJsonAsync($"/api/objects/{b}/contains", new CompositionEntry { ChildObjectId = a, RoleName = "a" });
        cycle.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var problem = await cycle.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("ruleId").GetString().ShouldBe("R-COMP-02");
        problem.GetProperty("detail").GetString()!.ShouldContain("A → B → A");

        var duplicate = await steward.PostAsJsonAsync($"/api/objects/{a}/contains", new CompositionEntry { ChildObjectId = b, RoleName = "B" });
        (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ruleId").GetString().ShouldBe("R-COMP-03");

        (await steward.GetAsync($"/api/objects/{a}/canonical")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await steward.GetAsync($"/api/objects/{Guid.NewGuid()}/canonical")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
#endif
