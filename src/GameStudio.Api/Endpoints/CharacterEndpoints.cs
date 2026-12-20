using GameStudio.Application;
using GameStudio.Contracts;
using GameStudio.SharedKernel;

namespace GameStudio.Api;

/// <summary>
/// The character management endpoints of the <c>/api/v1</c> surface.
/// </summary>
public static class CharacterEndpoints
{
    /// <summary>
    /// Maps the character endpoints.
    /// </summary>
    /// <param name="app">The route builder to map the endpoints on.</param>
    /// <returns>The route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapCharacterEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1").WithTags("Characters");

        group.MapGet("/projects/{projectId:guid}/characters", async Task<IResult> (
            Guid projectId,
            IProjectManagementService projectService,
            ICharacterManagementService characterService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            IReadOnlyList<CharacterDto> characters =
                await characterService.ListCharactersAsync(projectId, cancellationToken);

            IReadOnlyList<CharacterResponse> responses =
                [.. characters.Select(character => character.ToResponse())];

            return TypedResults.Ok(responses);
        })
        .Produces<IReadOnlyList<CharacterResponse>>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/projects/{projectId:guid}/characters", async Task<IResult> (
            Guid projectId,
            CreateCharacterRequest request,
            IProjectManagementService projectService,
            ICharacterManagementService characterService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            Result<CharacterDto> result = await characterService.CreateCharacterAsync(
                projectId,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.ToProblem(result);
            }

            return Results.Created($"/api/v1/characters/{result.Value.Id}", result.Value.ToResponse());
        })
        .Produces<CharacterResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/characters/{id:guid}", async Task<IResult> (
            Guid id,
            ICharacterManagementService characterService,
            CancellationToken cancellationToken) =>
        {
            CharacterDto? character = await characterService.GetCharacterAsync(id, cancellationToken);

            return character is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(character.ToResponse());
        })
        .Produces<CharacterResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/characters/{id:guid}", async Task<IResult> (
            Guid id,
            UpdateCharacterRequest request,
            ICharacterManagementService characterService,
            CancellationToken cancellationToken) =>
        {
            Result<CharacterDto> result = await characterService.UpdateCharacterAsync(
                id,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.CharacterNotFound)
                    ? TypedResults.NotFound()
                    : ApiResults.ToProblem(result);
            }

            return TypedResults.Ok(result.Value.ToResponse());
        })
        .Produces<CharacterResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/characters/{id:guid}", async Task<IResult> (
            Guid id,
            ICharacterManagementService characterService,
            CancellationToken cancellationToken) =>
        {
            Result result = await characterService.ArchiveCharacterAsync(id, cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.CharacterNotFound)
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
