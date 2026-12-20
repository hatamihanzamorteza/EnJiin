using GameStudio.Application;
using GameStudio.Contracts;
using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.Api;

/// <summary>
/// The world bible endpoints of the <c>/api/v1</c> surface: locations,
/// factions, items, quests and mechanics of a project.
/// </summary>
public static class WorldEndpoints
{
    /// <summary>
    /// Maps the world bible endpoints.
    /// </summary>
    /// <param name="app">The route builder to map the endpoints on.</param>
    /// <returns>The route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapWorldEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1").WithTags("World");

        group.MapGet("/projects/{projectId:guid}/world", async Task<IResult> (
            Guid projectId,
            WorldEntryKind? kind,
            IProjectManagementService projectService,
            IWorldService worldService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            IReadOnlyList<WorldEntryDto> entries =
                await worldService.ListWorldEntriesAsync(projectId, kind, cancellationToken);

            IReadOnlyList<WorldEntryResponse> responses =
                [.. entries.Select(entry => entry.ToResponse())];

            return TypedResults.Ok(responses);
        })
        .Produces<IReadOnlyList<WorldEntryResponse>>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/projects/{projectId:guid}/world", async Task<IResult> (
            Guid projectId,
            CreateWorldEntryRequest request,
            IProjectManagementService projectService,
            IWorldService worldService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            Result<WorldEntryDto> result = await worldService.CreateWorldEntryAsync(
                projectId,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.ToProblem(result);
            }

            return Results.Created($"/api/v1/world/{result.Value.Id}", result.Value.ToResponse());
        })
        .Produces<WorldEntryResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/world/{id:guid}", async Task<IResult> (
            Guid id,
            IWorldService worldService,
            CancellationToken cancellationToken) =>
        {
            WorldEntryDto? entry = await worldService.GetWorldEntryAsync(id, cancellationToken);

            return entry is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(entry.ToResponse());
        })
        .Produces<WorldEntryResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/world/{id:guid}", async Task<IResult> (
            Guid id,
            UpdateWorldEntryRequest request,
            IWorldService worldService,
            CancellationToken cancellationToken) =>
        {
            Result<WorldEntryDto> result = await worldService.UpdateWorldEntryAsync(
                id,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.WorldNotFound)
                    ? TypedResults.NotFound()
                    : ApiResults.ToProblem(result);
            }

            return TypedResults.Ok(result.Value.ToResponse());
        })
        .Produces<WorldEntryResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/world/{id:guid}", async Task<IResult> (
            Guid id,
            IWorldService worldService,
            CancellationToken cancellationToken) =>
        {
            Result result = await worldService.ArchiveWorldEntryAsync(id, cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.WorldNotFound)
                    ? TypedResults.NotFound()
                    : ApiResults.ToProblem(result);
            }

            return TypedResults.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
