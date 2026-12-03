#if DEBUG
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DataDictionary.Application.Items;
using DataDictionary.Application.Objects;
using DataDictionary.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class ItemApiTests(LocalDbFixture fixture) : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        await using var db = fixture.CreateContext();
        await CatalogueSeeder.SeedAsync(db);
    }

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

    private static async Task<(Guid ObjectId, Guid TextType)> SetUpAsync(HttpClient steward)
    {
        var obj = (await (await steward.PostAsJsonAsync("/api/objects", new ObjectDetail { Name = "Customer" })).Content.ReadFromJsonAsync<ObjectDetail>())!;
        var lookups = (await steward.GetFromJsonAsync<ItemLookups>("/api/items/lookups"))!;
        return (obj.Id, lookups.DataTypes.Single(t => t.Name == "Text").Id);
    }

    [Fact]
    public async Task R_SEC_01_Item_api_requires_sign_in_and_a_role()
    {
        using var factory = Factory();
        using var anonymous = factory.CreateClient();
        (await anonymous.GetAsync("/api/items")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var noRole = await SignedInAsync(factory, "norole");
        (await noRole.GetAsync("/api/items")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var integration = await SignedInAsync(factory, "integration");
        (await integration.GetAsync("/api/items")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task IT_SEC_01_Steward_creates_while_Reader_and_Admin_cannot_and_Reader_sees_no_drafts()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var (objectId, textType) = await SetUpAsync(steward);

        var created = await steward.PostAsJsonAsync("/api/items", new ItemDetail { ObjectId = objectId, FieldName = "Name", FieldLabel = "Name", DataTypeId = textType });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var item = (await created.Content.ReadFromJsonAsync<ItemDetail>())!;

        foreach (var user in new[] { "reader", "admin" })
        {
            using var other = await SignedInAsync(factory, user);
            (await other.PostAsJsonAsync("/api/items", new ItemDetail { ObjectId = objectId, FieldName = "X", FieldLabel = "X", DataTypeId = textType }))
                .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await other.PostAsJsonAsync("/api/items/preview", new ItemDetail())).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var reader = await SignedInAsync(factory, "reader");
        (await reader.GetFromJsonAsync<JsonElement>("/api/items")).GetProperty("total").GetInt32().ShouldBe(0);
        (await reader.GetAsync($"/api/items/{item.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task IT_API_04_A_broken_rule_is_422_with_the_rule_id_and_a_stale_update_is_409()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var (objectId, textType) = await SetUpAsync(steward);

        var bad = await steward.PostAsJsonAsync("/api/items",
            new ItemDetail { ObjectId = objectId, FieldName = "Pii", FieldLabel = "Pii", DataTypeId = textType, ContainsPii = true });
        bad.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await bad.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ruleId").GetString().ShouldBe("R-ITEM-08");

        var item = (await (await steward.PostAsJsonAsync("/api/items",
            new ItemDetail { ObjectId = objectId, FieldName = "Name", FieldLabel = "Name", DataTypeId = textType })).Content.ReadFromJsonAsync<ItemDetail>())!;
        var stale = (await steward.GetFromJsonAsync<ItemDetail>($"/api/items/{item.Id}"))!;
        item.FieldDescription = "fresh";
        (await steward.PutAsJsonAsync($"/api/items/{item.Id}", item)).StatusCode.ShouldBe(HttpStatusCode.OK);
        stale.FieldDescription = "stale";
        (await steward.PutAsJsonAsync($"/api/items/{item.Id}", stale)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CT_ITEM_Preview_returns_normalised_values_and_issues_with_fields_and_visibility()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var (objectId, textType) = await SetUpAsync(steward);

        var response = await steward.PostAsJsonAsync("/api/items/preview?changed=ContainsPii", new ItemDetail
        {
            ObjectId = objectId, FieldName = "X", FieldLabel = "X", DataTypeId = textType, Requirement = "Mandatory", ContainsPii = false, PiiCategory = "Email",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var preview = (await response.Content.ReadFromJsonAsync<ItemDetail>())!;
        preview.IsNullable.ShouldBeFalse();
        preview.MinOccurs.ShouldBe(1);
        preview.PiiCategory.ShouldBe("None");
        preview.Visibility!.ShowLength.ShouldBeTrue();
        preview.Visibility.ShowPiiDetails.ShouldBeFalse();
    }

    [Fact]
    public async Task IT_API_01_Delete_and_restore_round_trip_and_unknown_ids_are_404()
    {
        using var factory = Factory();
        using var steward = await SignedInAsync(factory, "steward");
        var (objectId, textType) = await SetUpAsync(steward);
        var item = (await (await steward.PostAsJsonAsync("/api/items",
            new ItemDetail { ObjectId = objectId, FieldName = "Name", FieldLabel = "Name", DataTypeId = textType })).Content.ReadFromJsonAsync<ItemDetail>())!;

        (await steward.DeleteAsync($"/api/items/{item.Id}?rowVersion={Uri.EscapeDataString(item.RowVersion!)}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await steward.GetAsync($"/api/items/{item.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await steward.PostAsync($"/api/items/{item.Id}/restore", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await steward.GetAsync($"/api/items/{item.Id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await steward.GetAsync($"/api/items/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
#endif
