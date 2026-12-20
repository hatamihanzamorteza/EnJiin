using GameStudio.Application;
using GameStudio.Contracts;
using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.Api;

/// <summary>
/// The production asset endpoints of the <c>/api/v1</c> surface.
/// </summary>
public static class AssetEndpoints
{
    /// <summary>
    /// Maps the asset endpoints.
    /// </summary>
    /// <param name="app">The route builder to map the endpoints on.</param>
    /// <returns>The route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapAssetEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1").WithTags("Assets");

        group.MapGet("/projects/{projectId:guid}/assets", async Task<IResult> (
            Guid projectId,
            AssetCategory? category,
            IProjectManagementService projectService,
            IAssetManagementService assetService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            IReadOnlyList<AssetDto> assets =
                await assetService.ListAssetsAsync(projectId, category, cancellationToken);

            IReadOnlyList<AssetResponse> responses = [.. assets.Select(asset => asset.ToResponse())];

            return TypedResults.Ok(responses);
        })
        .Produces<IReadOnlyList<AssetResponse>>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/projects/{projectId:guid}/assets", async Task<IResult> (
            Guid projectId,
            CreateAssetRequest request,
            IProjectManagementService projectService,
            IAssetManagementService assetService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            Result<AssetDto> result = await assetService.CreateAssetAsync(
                projectId,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.ToProblem(result);
            }

            return Results.Created($"/api/v1/assets/{result.Value.Id}", result.Value.ToResponse());
        })
        .Produces<AssetResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/assets/{id:guid}", async Task<IResult> (
            Guid id,
            IAssetManagementService assetService,
            CancellationToken cancellationToken) =>
        {
            AssetDto? asset = await assetService.GetAssetAsync(id, cancellationToken);

            return asset is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(asset.ToResponse());
        })
        .Produces<AssetResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/assets/{id:guid}", async Task<IResult> (
            Guid id,
            UpdateAssetRequest request,
            IAssetManagementService assetService,
            CancellationToken cancellationToken) =>
        {
            Result<AssetDto> result = await assetService.UpdateAssetAsync(
                id,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.AssetNotFound)
                    ? TypedResults.NotFound()
                    : ApiResults.ToProblem(result);
            }

            return TypedResults.Ok(result.Value.ToResponse());
        })
        .Produces<AssetResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/assets/{id:guid}", async Task<IResult> (
            Guid id,
            IAssetManagementService assetService,
            CancellationToken cancellationToken) =>
        {
            Result result = await assetService.ArchiveAssetAsync(id, cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.AssetNotFound)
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
