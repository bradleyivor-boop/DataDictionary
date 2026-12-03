using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;

namespace DataDictionary.Web.Api;

/// <summary>Item API (R-API): the same ItemService the UI uses; errors are problem details with the rule ID.</summary>
public static class ItemEndpoints
{
    public static void MapItemApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/items").AddEndpointFilter(CatalogueEndpoints.HandleErrorsAsync);

        group.MapGet("", async (Guid? objectId, Guid? dataTypeId, Guid? classificationId, Guid? glossaryTermId, Guid? retentionScheduleId, Guid? platformId,
                string? search, string? sort, bool? desc, int? skip, int? take, bool? includeDeleted, ItemService service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(
                new ItemQuery(objectId, new PagedQuery(search, sort, desc ?? false, skip ?? 0, take ?? 25))
                {
                    DataTypeId = dataTypeId, ClassificationId = classificationId, GlossaryTermId = glossaryTermId, RetentionScheduleId = retentionScheduleId, PlatformId = platformId,
                },
                includeDeleted ?? false, ct)));

        group.MapGet("lookups", async (ItemService service, CancellationToken ct) => Results.Ok(await service.LookupsAsync(ct)));

        group.MapGet("{id:guid}", async (Guid id, ItemService service, CancellationToken ct) => Results.Ok(await service.GetAsync(id, ct)));

        group.MapPost("preview", async (ItemDetail body, string? changed, ItemService service, CancellationToken ct) =>
            Results.Ok(await service.PreviewAsync(body, changed, ct)));

        group.MapPost("", async (ItemDetail body, ItemService service, CancellationToken ct) =>
        {
            body.Id = Guid.Empty;
            var created = await service.SaveAsync(body, ct);
            return Results.Created($"/api/items/{created.Id}", created);
        });

        group.MapPut("{id:guid}", async (Guid id, ItemDetail body, ItemService service, CancellationToken ct) =>
        {
            body.Id = id;
            return Results.Ok(await service.SaveAsync(body, ct));
        });

        group.MapDelete("{id:guid}", async (Guid id, string? rowVersion, ItemService service, CancellationToken ct) =>
        {
            await service.DeleteAsync(id, rowVersion, ct);
            return Results.NoContent();
        });

        group.MapPost("{id:guid}/restore", async (Guid id, ItemService service, CancellationToken ct) => Results.Ok(await service.RestoreAsync(id, ct)));
    }
}
