using GameStudio.Application;
using GameStudio.Contracts;

namespace GameStudio.Api;

/// <summary>
/// Maps the Contracts request records to application commands and the
/// application DTOs to the Contracts response records. Every member is a flat
/// one-to-one projection without logic; the application DTOs are never null.
/// </summary>
internal static class ApiMapper
{
    /// <summary>Maps a create-project request to the creation command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static CreateProjectCommand ToCommand(this CreateProjectRequest request) => new(
        request.Name, request.Description, request.TargetAudience, request.Genre, request.Scale,
        request.Engine, request.Perspective, request.Multiplayer, request.Complexity,
        request.VisualStyle, request.TargetPerformance, request.TargetPlatforms);

    /// <summary>Maps an update-project request to the update command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static UpdateProjectCommand ToCommand(this UpdateProjectRequest request) => new(
        request.Name, request.Description, request.TargetAudience, request.Genre, request.Scale,
        request.Engine, request.Perspective, request.Multiplayer, request.Complexity,
        request.VisualStyle, request.TargetPerformance, request.TargetPlatforms);

    /// <summary>Maps a create-character request to the creation command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static CreateCharacterCommand ToCommand(this CreateCharacterRequest request) => new(
        request.Name, request.IsPlayableCharacter, request.Age, request.Role, request.Summary);

    /// <summary>Maps an update-character request to the update command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static UpdateCharacterCommand ToCommand(this UpdateCharacterRequest request) =>
        new(request.Name, request.IsPlayableCharacter, request.Age, request.Role, request.Summary);

    /// <summary>Maps a create-relationship request to the creation command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static CreateRelationshipCommand ToCommand(this CreateRelationshipRequest request) =>
        new(request.SourceCharacterId, request.TargetCharacterId, request.Type, request.Sentiment, request.SourcePerspective);

    /// <summary>Maps an update-relationship request to the update command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static UpdateRelationshipCommand ToCommand(this UpdateRelationshipRequest request) =>
        new(request.Type, request.Sentiment, request.SourcePerspective);

    /// <summary>Maps a create-world-entry request to the creation command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static CreateWorldEntryCommand ToCommand(this CreateWorldEntryRequest request) =>
        new(request.Kind, request.Name, request.Summary);

    /// <summary>Maps an update-world-entry request to the update command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static UpdateWorldEntryCommand ToCommand(this UpdateWorldEntryRequest request) =>
        new(request.Name, request.Summary);

    /// <summary>Maps a create-asset request to the creation command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static CreateAssetCommand ToCommand(this CreateAssetRequest request) => new(
        request.Category, request.Name, request.Description, request.Status,
        request.Requirements, request.Notes, request.References);

    /// <summary>Maps an update-asset request to the update command.</summary>
    /// <param name="request">The request to map.</param>
    /// <returns>The mapped command.</returns>
    internal static UpdateAssetCommand ToCommand(this UpdateAssetRequest request) => new(
        request.Name, request.Description, request.Status,
        request.Requirements, request.Notes, request.References);

    /// <summary>Maps a project DTO to the wire response.</summary>
    /// <param name="dto">The DTO to map.</param>
    /// <returns>The mapped response.</returns>
    internal static ProjectResponse ToResponse(this ProjectDto dto) => new(
        dto.Id, dto.Name, dto.Slug, dto.Description, dto.Genre, dto.Scale, dto.Engine, dto.Perspective,
        dto.Multiplayer, dto.Complexity, dto.VisualStyle, dto.TargetAudience, dto.TargetPerformance,
        dto.TargetPlatforms, dto.CreatedUtc, dto.CreatedBy, dto.ModifiedUtc, dto.ModifiedBy, dto.IsArchived);

    /// <summary>Maps a created-project result to the wire response.</summary>
    /// <param name="result">The result to map.</param>
    /// <returns>The mapped response.</returns>
    internal static CreatedProjectResponse ToResponse(this CreatedProjectResult result) => new(
        result.Project.ToResponse(),
        [.. result.GeneratedFiles.Select(file => file.ToResponse())]);

    /// <summary>Maps a character DTO to the wire response.</summary>
    /// <param name="dto">The DTO to map.</param>
    /// <returns>The mapped response.</returns>
    internal static CharacterResponse ToResponse(this CharacterDto dto) => new(
        dto.Id, dto.ProjectId, dto.Name, dto.Slug, dto.IsPlayableCharacter, dto.Age, dto.Role,
        dto.Summary, dto.CreatedUtc, dto.ModifiedUtc, dto.IsArchived);

    /// <summary>Maps a relationship DTO to the wire response.</summary>
    /// <param name="dto">The DTO to map.</param>
    /// <returns>The mapped response.</returns>
    internal static RelationshipResponse ToResponse(this RelationshipDto dto) => new(
        dto.Id, dto.ProjectId, dto.SourceCharacterId, dto.TargetCharacterId, dto.Type, dto.Sentiment,
        dto.SourcePerspective, dto.CreatedUtc, dto.ModifiedUtc);

    /// <summary>Maps a world-entry DTO to the wire response.</summary>
    /// <param name="dto">The DTO to map.</param>
    /// <returns>The mapped response.</returns>
    internal static WorldEntryResponse ToResponse(this WorldEntryDto dto) => new(
        dto.Id, dto.ProjectId, dto.Kind, dto.Name, dto.Slug, dto.Summary,
        dto.CreatedUtc, dto.ModifiedUtc, dto.IsArchived);

    /// <summary>Maps an asset DTO to the wire response.</summary>
    /// <param name="dto">The DTO to map.</param>
    /// <returns>The mapped response.</returns>
    internal static AssetResponse ToResponse(this AssetDto dto) => new(
        dto.Id, dto.ProjectId, dto.Category, dto.Name, dto.Description, dto.Status, dto.Requirements,
        dto.Notes, dto.References, dto.CreatedUtc, dto.ModifiedUtc, dto.IsArchived);

    /// <summary>Maps a documentation-entry DTO to the wire response.</summary>
    /// <param name="dto">The DTO to map.</param>
    /// <returns>The mapped response.</returns>
    internal static DocumentationEntryResponse ToResponse(this DocumentationEntryDto dto) =>
        new(dto.Id, dto.ProjectId, dto.Area, dto.RelativePath, dto.GeneratedUtc);

    /// <summary>Maps a generated-file DTO to the wire response.</summary>
    /// <param name="dto">The DTO to map.</param>
    /// <returns>The mapped response.</returns>
    internal static GeneratedFileResponse ToResponse(this GeneratedFileDto dto) =>
        new(dto.RelativePath, dto.Area);
}
