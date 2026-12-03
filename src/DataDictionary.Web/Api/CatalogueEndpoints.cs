using DataDictionary.Application.Catalogues;

namespace DataDictionary.Web.Api;

/// <summary>
/// Catalogue API (R-API): the same CatalogueService the UI uses. Errors are RFC 9457 problem details; rule violations
/// carry the rule ID in the "ruleId" extension (IT-API-04). Authorisation is by role inside the service; the route itself
/// needs an authenticated caller through the fallback policy.
/// </summary>
public static class CatalogueEndpoints
{
    public static void MapCatalogueApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/catalogues/{kind}").AddEndpointFilter(HandleErrorsAsync);

        group.MapGet("", async (string kind, string? search, string? sort, bool? desc, int? skip, int? take, CatalogueService service, CancellationToken ct) =>
            Parse(kind, out var k)
                ? Results.Ok(await service.ListAsync(k, new PagedQuery(search, sort, desc ?? false, skip ?? 0, take ?? 25), ct))
                : UnknownCatalogue(kind));

        group.MapGet("lookup", async (string kind, CatalogueService service, CancellationToken ct) =>
            Parse(kind, out var k) ? Results.Ok(await service.LookupAsync(k, ct)) : UnknownCatalogue(kind));

        group.MapGet("{id:guid}", async (string kind, Guid id, CatalogueService service, CancellationToken ct) =>
            Parse(kind, out var k) ? Results.Ok(await service.GetAsync(k, id, ct)) : UnknownCatalogue(kind));

        group.MapPost("", async (string kind, CatalogueEntry body, CatalogueService service, CancellationToken ct) =>
        {
            if (!Parse(kind, out var k))
            {
                return UnknownCatalogue(kind);
            }

            body.Id = Guid.Empty;
            var created = await service.SaveAsync(k, body, ct);
            return Results.Created($"/api/catalogues/{kind}/{created.Id}", created);
        });

        group.MapPut("{id:guid}", async (string kind, Guid id, CatalogueEntry body, CatalogueService service, CancellationToken ct) =>
        {
            if (!Parse(kind, out var k))
            {
                return UnknownCatalogue(kind);
            }

            body.Id = id;
            return Results.Ok(await service.SaveAsync(k, body, ct));
        });

        group.MapDelete("{id:guid}", async (string kind, Guid id, string? rowVersion, CatalogueService service, CancellationToken ct) =>
        {
            if (!Parse(kind, out var k))
            {
                return UnknownCatalogue(kind);
            }

            await service.DeleteAsync(k, id, rowVersion, ct);
            return Results.NoContent();
        });
    }

    private static bool Parse(string slug, out CatalogueKind kind) => CatalogueKinds.TryParse(slug, out kind);

    private static IResult UnknownCatalogue(string slug) =>
        Results.Problem(title: "Unknown catalogue", detail: $"'{slug}' is not a catalogue.", statusCode: StatusCodes.Status404NotFound);

    internal static async ValueTask<object?> HandleErrorsAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (BusinessRuleException ex)
        {
            return Results.Problem(
                title: "A business rule was broken",
                detail: ex.Message,
                statusCode: StatusCodes.Status422UnprocessableEntity,
                extensions: new Dictionary<string, object?> { ["ruleId"] = ex.RuleId });
        }
        catch (ConcurrencyConflictException ex)
        {
            return Results.Problem(title: "Conflict", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (ForbiddenException ex)
        {
            return Results.Problem(title: "Forbidden", detail: ex.Message, statusCode: StatusCodes.Status403Forbidden);
        }
        catch (NotFoundException ex)
        {
            return Results.Problem(title: "Not found", detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
    }
}
