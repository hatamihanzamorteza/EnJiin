using GameStudio.Application;
using GameStudio.Contracts;
using GameStudio.SharedKernel;

namespace GameStudio.Api;

/// <summary>
/// The character relationship endpoints of the <c>/api/v1</c> surface.
/// Relationships are strictly directional: a row describes only how the source
/// character relates to the target character.
/// </summary>
public static class RelationshipEndpoints
{
    /// <summary>
    /// Maps the relationship endpoints.
    /// </summary>
    /// <param name="app">The route builder to map the endpoints on.</param>
    /// <returns>The route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapRelationshipEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1").WithTags("Relationships");

        group.MapGet("/projects/{projectId:guid}/relationships", async Task<IResult> (
            Guid projectId,
            IProjectManagementService projectService,
            ICharacterManagementService characterService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            IReadOnlyList<RelationshipDto> relationships =
                await characterService.ListRelationshipsAsync(projectId, cancellationToken);

            IReadOnlyList<RelationshipResponse> responses =
                [.. relationships.Select(relationship => relationship.ToResponse())];

            return TypedResults.Ok(responses);
        })
        .Produces<IReadOnlyList<RelationshipResponse>>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/projects/{projectId:guid}/relationships", async Task<IResult> (
            Guid projectId,
            CreateRelationshipRequest request,
            IProjectManagementService projectService,
            ICharacterManagementService characterService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            Result<RelationshipDto> result = await characterService.DefineRelationshipAsync(
                projectId,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.ToProblem(result);
            }

            return Results.Created($"/api/v1/relationships/{result.Value.Id}", result.Value.ToResponse());
        })
        .Produces<RelationshipResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/relationships/{id:guid}", async Task<IResult> (
            Guid id,
            UpdateRelationshipRequest request,
            ICharacterManagementService characterService,
            CancellationToken cancellationToken) =>
        {
            Result<RelationshipDto> result = await characterService.UpdateRelationshipAsync(
                id,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.RelationshipNotFound)
                    ? TypedResults.NotFound()
                    : ApiResults.ToProblem(result);
            }

            return TypedResults.Ok(result.Value.ToResponse());
        })
        .Produces<RelationshipResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
