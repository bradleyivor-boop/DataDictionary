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
public class ObjectApiTests(LocalDbFixture fixture) : IAsyncLifetime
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

    [Fact]
    public async Task R_SEC_01_Object_api_requires_sign_in_and_a_role()
    {
        using var factory = Factory();
        using var anonymous = factory.CreateClient();
        (await anonymous.GetAsync("/api/objects")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var noRole = await SignedInAsync(factory, "norole");
        (await noRole.GetAsync("/api/objects")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var integration = await SignedInAsync(factory, "integration");
        (await integration.GetAsync("/api/objects")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task IT_SEC_01_Steward_creates_Admin_and_Reader_cannot_and_Reader_does_not_see_drafts()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var created = await steward.PostAsJsonAsync("/api/objects", new ObjectDetail { Name = "Customer", ObjectType = "MasterData" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var detail = (await created.Content.ReadFromJsonAsync<ObjectDetail>())!;
        detail.RevisionState.ShouldBe("Draft");

        using var admin = await SignedInAsync(factory, "admin");
        (await admin.PostAsJsonAsync("/api/objects", new ObjectDetail { Name = "X" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await admin.GetFromJsonAsync<JsonElement>("/api/objects")).GetProperty("total").GetInt32().ShouldBe(1);

        using var reader = await SignedInAsync(factory, "reader");
        (await reader.PostAsJsonAsync("/api/objects", new ObjectDetail { Name = "X" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await reader.GetFromJsonAsync<JsonElement>("/api/objects")).GetProperty("total").GetInt32().ShouldBe(0);
        (await reader.GetAsync($"/api/objects/{detail.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task IT_API_04_Rule_violations_carry_the_rule_id_and_conflicts_are_409()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");

        var bad = await steward.PostAsJsonAsync("/api/objects", new ObjectDetail { Name = "Bad", ObjectType = "Nope" });
        bad.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await bad.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ruleId").GetString().ShouldBe("R-OBJ-02");

        var detail = (await (await steward.PostAsJsonAsync("/api/objects", new ObjectDetail { Name = "Order" })).Content.ReadFromJsonAsync<ObjectDetail>())!;
        var stale = await steward.GetFromJsonAsync<ObjectDetail>($"/api/objects/{detail.Id}");
        detail.BusinessDefinition = "fresh";
        (await steward.PutAsJsonAsync($"/api/objects/{detail.Id}", detail)).StatusCode.ShouldBe(HttpStatusCode.OK);
        stale!.BusinessDefinition = "stale";
        (await steward.PutAsJsonAsync($"/api/objects/{detail.Id}", stale)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task IT_API_01_Owners_are_added_removed_and_the_object_deleted_and_restored()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var detail = (await (await steward.PostAsJsonAsync("/api/objects", new ObjectDetail { Name = "Invoice" })).Content.ReadFromJsonAsync<ObjectDetail>())!;

        var withOwner = (await (await steward.PostAsJsonAsync($"/api/objects/{detail.Id}/owners",
            new OwnerEntry { Role = "Owner", PrincipalType = "User", PrincipalId = "oid-1", DisplayName = "Ada" })).Content.ReadFromJsonAsync<ObjectDetail>())!;
        withOwner.Owners.ShouldHaveSingleItem();

        var removed = await steward.DeleteAsync($"/api/objects/{detail.Id}/owners/{withOwner.Owners[0].Id}");
        removed.StatusCode.ShouldBe(HttpStatusCode.OK);

        var current = (await steward.GetFromJsonAsync<ObjectDetail>($"/api/objects/{detail.Id}"))!;
        (await steward.DeleteAsync($"/api/objects/{detail.Id}?rowVersion={Uri.EscapeDataString(current.RowVersion!)}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await steward.GetAsync($"/api/objects/{detail.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await steward.PostAsync($"/api/objects/{detail.Id}/restore", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await steward.GetAsync($"/api/objects/{detail.Id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
#endif
