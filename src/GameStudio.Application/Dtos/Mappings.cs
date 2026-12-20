using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Maps domain aggregates to the application-layer DTOs.
/// </summary>
internal static class Mappings
{
    /// <summary>Maps a project aggregate to its DTO; <see cref="ProjectDto.IsArchived"/> mirrors the soft-delete flag.</summary>
    /// <param name="project">The project to map.</param>
    /// <returns>The mapped DTO.</returns>
    internal static ProjectDto ToDto(this GameProject project)
    {
        return new ProjectDto(
            project.Id,
            project.Name,
            project.Slug.Value,
            project.Description,
            project.Genre,
            project.Scale,
            project.Engine,
            project.Perspective,
            project.Multiplayer,
            project.Complexity,
            project.VisualStyle,
            project.TargetAudience,
            project.TargetPerformance,
            [.. project.TargetPlatforms],
            project.CreatedUtc,
            project.CreatedBy,
            project.ModifiedUtc,
            project.ModifiedBy,
            project.IsDeleted);
    }

    /// <summary>Maps a character aggregate to its DTO; <see cref="CharacterDto.IsArchived"/> mirrors the soft-delete flag.</summary>
    /// <param name="character">The character to map.</param>
    /// <returns>The mapped DTO.</returns>
    internal static CharacterDto ToDto(this Character character)
    {
        return new CharacterDto(
            character.Id,
            character.ProjectId,
            character.Name,
            character.Slug,
            character.IsPlayableCharacter,
            character.Age,
            character.Role,
            character.Summary,
            character.CreatedUtc,
            character.ModifiedUtc,
            character.IsDeleted);
    }

    /// <summary>Maps a relationship aggregate to its DTO.</summary>
    /// <param name="relationship">The relationship to map.</param>
    /// <returns>The mapped DTO.</returns>
    internal static RelationshipDto ToDto(this CharacterRelationship relationship)
    {
        return new RelationshipDto(
            relationship.Id,
            relationship.ProjectId,
            relationship.SourceCharacterId,
            relationship.TargetCharacterId,
            relationship.Type,
            relationship.Sentiment,
            relationship.SourcePerspective,
            relationship.CreatedUtc,
            relationship.ModifiedUtc);
    }

    /// <summary>Maps a world entry aggregate to its DTO; <see cref="WorldEntryDto.IsArchived"/> mirrors the soft-delete flag.</summary>
    /// <param name="entry">The world entry to map.</param>
    /// <returns>The mapped DTO.</returns>
    internal static WorldEntryDto ToDto(this WorldEntry entry)
    {
        return new WorldEntryDto(
            entry.Id,
            entry.ProjectId,
            entry.Kind,
            entry.Name,
            entry.Slug,
            entry.Summary,
            entry.CreatedUtc,
            entry.ModifiedUtc,
            entry.IsDeleted);
    }

    /// <summary>Maps an asset aggregate to its DTO; <see cref="AssetDto.IsArchived"/> mirrors the soft-delete flag.</summary>
    /// <param name="asset">The asset to map.</param>
    /// <returns>The mapped DTO.</returns>
    internal static AssetDto ToDto(this GameAsset asset)
    {
        return new AssetDto(
            asset.Id,
            asset.ProjectId,
            asset.Category,
            asset.Name,
            asset.Description,
            asset.Status,
            asset.Requirements,
            asset.Notes,
            [.. asset.References],
            asset.CreatedUtc,
            asset.ModifiedUtc,
            asset.IsDeleted);
    }

    /// <summary>Maps a documentation registry entry to its DTO.</summary>
    /// <param name="entry">The registry entry to map.</param>
    /// <returns>The mapped DTO.</returns>
    internal static DocumentationEntryDto ToDto(this DocumentationEntry entry)
    {
        return new DocumentationEntryDto(
            entry.Id,
            entry.ProjectId,
            entry.Area,
            entry.RelativePath,
            entry.GeneratedUtc);
    }

    /// <summary>Maps a generated file to its DTO.</summary>
    /// <param name="file">The generated file to map.</param>
    /// <returns>The mapped DTO.</returns>
    internal static GeneratedFileDto ToDto(this GeneratedFile file)
    {
        return new GeneratedFileDto(file.RelativePath, file.Area);
    }

    /// <summary>Maps a list of generated files to their DTOs.</summary>
    /// <param name="files">The generated files to map.</param>
    /// <returns>The mapped DTOs.</returns>
    internal static IReadOnlyList<GeneratedFileDto> ToDtos(this IReadOnlyList<GeneratedFile> files)
    {
        return [.. files.Select(file => file.ToDto())];
    }
}
