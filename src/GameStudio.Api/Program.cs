using System.Text.Json.Serialization;
using GameStudio.Application;
using GameStudio.Infrastructure;
using GameStudio.Persistence;

namespace GameStudio.Api;

/// <summary>
/// The composition root and entry point of the EnJiin HTTP API. It hosts the
/// same application, infrastructure and persistence layers as the desktop
/// client behind a versioned minimal-API surface under <c>/api/v1</c>.
/// </summary>
public static class Program
{
    private const string CorsPolicyName = "default";

    /// <summary>
    /// Builds the web application, wires the layers and runs the host.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <remarks>
    /// EF Core migrations are applied with the dotnet-ef CLI or by the
    /// desktop startup; the API host never migrates the database on boot.
    /// </remarks>
    public static void Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        // The same layer registrations as the desktop host.
        builder.Services
            .AddApplication()
            .AddInfrastructure(builder.Configuration)
            .AddPersistence(builder.Configuration);

        // OpenAPI document, served at /openapi/v1.json.
        builder.Services.AddOpenApi();

        // Enums travel as strings on the wire, for clients and humans alike.
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        // Open CORS for the future web clients; tightened down later.
        builder.Services.AddCors(options => options.AddPolicy(CorsPolicyName, policy => policy
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader()));

        WebApplication app = builder.Build();

        app.UseCors(CorsPolicyName);
        app.UseMiddleware<ExceptionHandlingMiddleware>();
        app.MapOpenApi();

        app.MapProjectEndpoints();
        app.MapCharacterEndpoints();
        app.MapRelationshipEndpoints();
        app.MapWorldEndpoints();
        app.MapAssetEndpoints();
        app.MapDocumentationEndpoints();

        app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).WithTags("Health");

        app.Run();
    }
}
