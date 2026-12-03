using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Objects;

namespace DataDictionary.Web.Api;

/// <summary>Object API (R-API): the same ObjectService the UI uses; errors are problem details with the rule ID.</summary>
public static class ObjectEndpoints
{
    public static void MapObjectApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/objects").AddEndpointFilter(CatalogueEndpoints.HandleErrorsAsync);

        group.MapGet("", async (string? search, string? sort, bool? desc, int? skip, int? take, bool? includeDeleted, Guid? domainId, Guid? retentionScheduleId, Guid? platformId, ObjectService service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(new PagedQuery(search, sort, desc ?? false, skip ?? 0, take ?? 25), includeDeleted ?? false,
                new ObjectFilter(domainId, retentionScheduleId, platformId), ct)));

        // How objects fit together: what an object contains, what contains it, and its canonical field list (R-COMP).
        group.MapGet("{id:guid}/relations", async (Guid id, CompositionService service, CancellationToken ct) => Results.Ok(await service.RelationsAsync(id, ct)));

        group.MapGet("{id:guid}/tree", async (Guid id, CompositionService service, CancellationToken ct) => Results.Ok(await service.TreeAsync(id, ct)));

        group.MapGet("{id:guid}/canonical", async (Guid id, CompositionService service, CancellationToken ct) => Results.Ok(await service.CanonicalListAsync(id, ct)));

        group.MapPost("{id:guid}/contains", async (Guid id, CompositionEntry body, CompositionService service, CancellationToken ct) =>
        {
            body.Id = Guid.Empty;
            body.ParentObjectId = id;
            return Results.Ok(await service.AddAsync(body, ct));
        });

        group.MapPut("{id:guid}/contains/{linkId:guid}", async (Guid id, Guid linkId, CompositionEntry body, CompositionService service, CancellationToken ct) =>
        {
            body.Id = linkId;
            body.ParentObjectId = id;
            return Results.Ok(await service.UpdateAsync(body, ct));
        });

        group.MapDelete("{id:guid}/contains/{linkId:guid}", async (Guid id, Guid linkId, string? rowVersion, CompositionService service, CancellationToken ct) =>
            Results.Ok(await service.RemoveAsync(linkId, rowVersion, ct)));

        group.MapGet("lookups", async (ObjectService service, CancellationToken ct) => Results.Ok(await service.LookupsAsync(ct)));

        group.MapGet("{id:guid}", async (Guid id, ObjectService service, CancellationToken ct) => Results.Ok(await service.GetAsync(id, ct)));

        group.MapPost("", async (ObjectDetail body, ObjectService service, CancellationToken ct) =>
        {
            body.Id = Guid.Empty;
            var created = await service.SaveAsync(body, ct);
            return Results.Created($"/api/objects/{created.Id}", created);
        });

        group.MapPut("{id:guid}", async (Guid id, ObjectDetail body, ObjectService service, CancellationToken ct) =>
        {
            body.Id = id;
            return Results.Ok(await service.SaveAsync(body, ct));
        });

        group.MapDelete("{id:guid}", async (Guid id, string? rowVersion, ObjectService service, CancellationToken ct) =>
        {
            await service.DeleteAsync(id, rowVersion, ct);
            return Results.NoContent();
        });

        group.MapPost("{id:guid}/restore", async (Guid id, ObjectService service, CancellationToken ct) => Results.Ok(await service.RestoreAsync(id, ct)));

        group.MapPost("{id:guid}/owners", async (Guid id, OwnerEntry body, ObjectService service, CancellationToken ct) =>
            Results.Ok(await service.AddOwnerAsync(id, body, ct)));

        group.MapDelete("{id:guid}/owners/{ownerId:guid}", async (Guid id, Guid ownerId, ObjectService service, CancellationToken ct) =>
            Results.Ok(await service.RemoveOwnerAsync(id, ownerId, ct)));
    }
}
