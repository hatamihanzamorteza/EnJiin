using GameStudio.Application;
using GameStudio.Contracts;
using GameStudio.SharedKernel;

namespace GameStudio.Api;

/// <summary>
/// The project management endpoints of the <c>/api/v1</c> surface.
/// </summary>
public static class ProjectEndpoints
{
    /// <summary>
    /// Maps the project endpoints.
    /// </summary>
    /// <param name="app">The route builder to map the endpoints on.</param>
    /// <returns>The route builder, for chaining.</returns>
    /// <remarks>
    /// The project list is intentionally unpaginated; paging arrives together
    /// with the first web client.
    /// </remarks>
    public static IEndpointRouteBuilder MapProjectEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1").WithTags("Projects");

        group.MapPost("/projects", async Task<IResult> (
            CreateProjectRequest request,
            IProjectManagementService projectService,
            CancellationToken cancellationToken) =>
        {
            Result<CreatedProjectResult> result = await projectService.CreateProjectAsync(
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.ToProblem(result);
            }

            return Results.Created($"/api/v1/projects/{result.Value.Project.Id}", result.Value.ToResponse());
        })
        .Produces<CreatedProjectResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem();

        group.MapGet("/projects", async Task<IResult> (
            IProjectManagementService projectService,
            CancellationToken cancellationToken) =>
        {
            IReadOnlyList<ProjectDto> projects = await projectService.ListProjectsAsync(cancellationToken);
            IReadOnlyList<ProjectResponse> responses = [.. projects.Select(project => project.ToResponse())];

            return TypedResults.Ok(responses);
        })
        .Produces<IReadOnlyList<ProjectResponse>>();

        group.MapGet("/projects/{id:guid}", async Task<IResult> (
            Guid id,
            IProjectManagementService projectService,
            CancellationToken cancellationToken) =>
        {
            ProjectDto? project = await projectService.GetProjectAsync(id, cancellationToken);

            return project is null
                ? TypedResults.NotFound()
                : TypedResults.Ok(project.ToResponse());
        })
        .Produces<ProjectResponse>()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/projects/{id:guid}", async Task<IResult> (
            Guid id,
            UpdateProjectRequest request,
            IProjectManagementService projectService,
            CancellationToken cancellationToken) =>
        {
            Result<ProjectDto> result = await projectService.UpdateProjectAsync(
                id,
                request.ToCommand(),
                cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.ProjectNotFound)
                    ? TypedResults.NotFound()
                    : ApiResults.ToProblem(result);
            }

            return TypedResults.Ok(result.Value.ToResponse());
        })
        .Produces<ProjectResponse>()
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/projects/{id:guid}", async Task<IResult> (
            Guid id,
            IProjectManagementService projectService,
            CancellationToken cancellationToken) =>
        {
            Result result = await projectService.ArchiveProjectAsync(id, cancellationToken);

            if (result.IsFailure)
            {
                return ApiResults.IsNotFound(result, ApiResults.ProjectNotFound)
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
