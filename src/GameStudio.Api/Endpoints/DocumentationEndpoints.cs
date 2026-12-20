using GameStudio.Application;
using GameStudio.Contracts;
using GameStudio.SharedKernel;

namespace GameStudio.Api;

/// <summary>
/// The documentation workspace endpoints of the <c>/api/v1</c> surface: the
/// registered file index, the content of registered files and the project
/// structure regeneration.
/// </summary>
public static class DocumentationEndpoints
{
    /// <summary>
    /// Maps the documentation endpoints.
    /// </summary>
    /// <param name="app">The route builder to map the endpoints on.</param>
    /// <returns>The route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapDocumentationEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1").WithTags("Documentation");

        group.MapGet("/projects/{projectId:guid}/documentation", async Task<IResult> (
            Guid projectId,
            IProjectManagementService projectService,
            IDocumentationService documentationService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            IReadOnlyList<DocumentationEntryDto> entries =
                await documentationService.ListFilesAsync(projectId, cancellationToken);

            IReadOnlyList<DocumentationEntryResponse> responses =
                [.. entries.Select(entry => entry.ToResponse())];

            return TypedResults.Ok(responses);
        })
        .Produces<IReadOnlyList<DocumentationEntryResponse>>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/projects/{projectId:guid}/documentation/content", async Task<IResult> (
            Guid projectId,
            string path,
            IProjectManagementService projectService,
            IDocumentationService documentationService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            // Only files registered for the project are readable; the
            // application layer combines the workspace root with the
            // registered relative path.
            Result<string> result = await documentationService.ReadFileAsync(
                projectId,
                path,
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.ToProblem(result);
            }

            return TypedResults.Ok(new DocumentationContentResponse(path, result.Value));
        })
        .Produces<DocumentationContentResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/projects/{projectId:guid}/documentation/regenerate", async Task<IResult> (
            Guid projectId,
            IProjectManagementService projectService,
            IDocumentationService documentationService,
            CancellationToken cancellationToken) =>
        {
            if (await projectService.GetProjectAsync(projectId, cancellationToken) is null)
            {
                return TypedResults.NotFound();
            }

            Result<IReadOnlyList<GeneratedFileDto>> result =
                await documentationService.RegenerateProjectStructureAsync(projectId, cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.ToProblem(result);
            }

            IReadOnlyList<GeneratedFileResponse> responses =
                [.. result.Value.Select(file => file.ToResponse())];

            return TypedResults.Ok(responses);
        })
        .Produces<IReadOnlyList<GeneratedFileResponse>>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
