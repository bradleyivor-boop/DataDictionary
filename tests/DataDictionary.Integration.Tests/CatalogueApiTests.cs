#if DEBUG
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DataDictionary.Application.Catalogues;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace DataDictionary.Integration.Tests;

[Collection(LocalDbTestGroup.Name)]
public class CatalogueApiTests(LocalDbFixture fixture) : IAsyncLifetime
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

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task R_SEC_01_Catalogue_api_requires_a_signed_in_caller()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();

        (await client.GetAsync("/api/catalogues/platforms")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task IT_SEC_03_A_signed_in_user_with_no_role_is_forbidden()
    {
        using var factory = Factory();
        using var client = await SignedInAsync(factory, "norole");

        (await client.GetAsync("/api/catalogues/platforms")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task IT_SEC_01_Reader_can_read_but_not_write_and_steward_can_write_glossary_but_not_classification()
    {
        using var factory = Factory();
        using var admin = await SignedInAsync(factory, "admin");
        (await admin.PostAsJsonAsync("/api/catalogues/platforms", new CatalogueEntry { Name = "Oracle" })).StatusCode.ShouldBe(HttpStatusCode.Created);

        using var reader = await SignedInAsync(factory, "reader");
        (await reader.GetAsync("/api/catalogues/platforms")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await reader.PostAsJsonAsync("/api/catalogues/platforms", new CatalogueEntry { Name = "X" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var steward = await SignedInAsync(factory, "steward");
        (await steward.PostAsJsonAsync("/api/catalogues/glossary", new CatalogueEntry { Name = "Customer" })).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await steward.PostAsJsonAsync("/api/catalogues/classification-levels",
            new CatalogueEntry { Name = "Secret", ChangeNote = "n", ApprovalReference = "A" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task IT_API_01_Create_list_update_and_delete_round_trip()
    {
        using var factory = Factory();
        using var admin = await SignedInAsync(factory, "admin");

        var created = await admin.PostAsJsonAsync("/api/catalogues/platforms", new CatalogueEntry { Name = "Snowflake" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var entry = (await created.Content.ReadFromJsonAsync<CatalogueEntry>())!;
        created.Headers.Location!.ToString().ShouldEndWith($"/api/catalogues/platforms/{entry.Id}");

        var list = await admin.GetFromJsonAsync<JsonElement>("/api/catalogues/platforms?search=snow&take=5");
        list.GetProperty("total").GetInt32().ShouldBe(1);

        entry.Description = "Cloud warehouse";
        var put = await admin.PutAsJsonAsync($"/api/catalogues/platforms/{entry.Id}", entry);
        put.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = (await put.Content.ReadFromJsonAsync<CatalogueEntry>())!;

        (await admin.DeleteAsync($"/api/catalogues/platforms/{entry.Id}?rowVersion={Uri.EscapeDataString(updated.RowVersion!)}"))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.GetAsync($"/api/catalogues/platforms/{entry.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task IT_API_04_Rule_violations_are_problem_details_with_the_rule_id()
    {
        using var factory = Factory();
        using var admin = await SignedInAsync(factory, "admin");

        var response = await admin.PostAsJsonAsync("/api/catalogues/classification-levels", new CatalogueEntry { Name = "Secret", ChangeNote = "add" });

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var problem = await ProblemAsync(response);
        problem.GetProperty("ruleId").GetString().ShouldBe("R-CAT-01");
        problem.GetProperty("detail").GetString()!.ShouldContain("Approval reference");
        problem.GetProperty("status").GetInt32().ShouldBe(422);
    }

    [Fact]
    public async Task AC_P1_07_A_stale_update_gets_409_and_unknown_catalogue_or_id_gets_404()
    {
        using var factory = Factory();
        using var admin = await SignedInAsync(factory, "admin");
        var entry = (await (await admin.PostAsJsonAsync("/api/catalogues/glossary", new CatalogueEntry { Name = "Order" })).Content.ReadFromJsonAsync<CatalogueEntry>())!;

        var stale = new CatalogueEntry { Id = entry.Id, Name = "Order", Description = "stale", RowVersion = entry.RowVersion };
        entry.Description = "fresh";
        (await admin.PutAsJsonAsync($"/api/catalogues/glossary/{entry.Id}", entry)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await admin.PutAsJsonAsync($"/api/catalogues/glossary/{entry.Id}", stale)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await admin.GetAsync("/api/catalogues/nonsense")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.GetAsync($"/api/catalogues/glossary/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
#endif
