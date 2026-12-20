using GameStudio.SharedKernel;

namespace GameStudio.Application;

/// <summary>
/// The stable error catalog of the application layer. Every code is a
/// machine-readable contract shared with the API and UI layers; descriptions
/// are the default human-readable explanations.
/// </summary>
internal static class ErrorCatalog
{
    // Project
    internal static readonly Error ProjectNameRequired = new("Project.NameRequired", "The project name is required.");
    internal static readonly Error ProjectNameTooLong = new("Project.NameTooLong", "The project name must not exceed 100 characters.");
    internal static readonly Error ProjectDescriptionTooLong = new("Project.DescriptionTooLong", "The project description must not exceed 2000 characters.");
    internal static readonly Error ProjectTargetAudienceTooLong = new("Project.TargetAudienceTooLong", "The target audience must not exceed 200 characters.");
    internal static readonly Error ProjectTargetPerformanceTooLong = new("Project.TargetPerformanceTooLong", "The target performance must not exceed 200 characters.");
    internal static readonly Error ProjectPlatformsRequired = new("Project.PlatformsRequired", "At least one target platform is required.");
    internal static readonly Error ProjectSlugGenerationFailed = new("Project.SlugGenerationFailed", "A valid workspace slug could not be generated from the project name.");
    internal static readonly Error ProjectSlugTaken = new("Project.SlugTaken", "A project with this slug already exists.");
    internal static readonly Error ProjectNotFound = new("Project.NotFound", "The project was not found.");
    internal static readonly Error ProjectStructureGenerationFailed = new("Project.StructureGenerationFailed", "Generating the project structure failed.");

    // Character
    internal static readonly Error CharacterNameRequired = new("Character.NameRequired", "The character name is required.");
    internal static readonly Error CharacterNameTooLong = new("Character.NameTooLong", "The character name must not exceed 100 characters.");
    internal static readonly Error CharacterAgeInvalid = new("Character.AgeInvalid", "The character age must be between 0 and 200.");
    internal static readonly Error CharacterSummaryTooLong = new("Character.SummaryTooLong", "The character summary must not exceed 1000 characters.");
    internal static readonly Error CharacterSlugGenerationFailed = new("Character.SlugGenerationFailed", "A valid slug could not be generated from the character name.");
    internal static readonly Error CharacterSlugTaken = new("Character.SlugTaken", "A character with this slug already exists in the project.");
    internal static readonly Error CharacterNotFound = new("Character.NotFound", "The character was not found in the project.");
    internal static readonly Error CharacterDocumentationFailed = new("Character.DocumentationFailed", "Generating the character documentation failed.");

    // Relationship
    internal static readonly Error RelationshipSelfReference = new("Relationship.SelfReference", "A character cannot have a relationship with itself.");
    internal static readonly Error RelationshipAlreadyDefined = new("Relationship.AlreadyDefined", "A relationship in this direction already exists between the two characters.");
    internal static readonly Error RelationshipNotFound = new("Relationship.NotFound", "The relationship was not found.");
    internal static readonly Error RelationshipDocumentationFailed = new("Relationship.DocumentationFailed", "Generating the relationship documentation failed.");

    // World
    internal static readonly Error WorldNameRequired = new("World.NameRequired", "The world entry name is required.");
    internal static readonly Error WorldNameTooLong = new("World.NameTooLong", "The world entry name must not exceed 100 characters.");
    internal static readonly Error WorldSummaryTooLong = new("World.SummaryTooLong", "The world entry summary must not exceed 1000 characters.");
    internal static readonly Error WorldSlugGenerationFailed = new("World.SlugGenerationFailed", "A valid slug could not be generated from the world entry name.");
    internal static readonly Error WorldSlugTaken = new("World.SlugTaken", "A world entry with this slug already exists in the project for this kind.");
    internal static readonly Error WorldNotFound = new("World.NotFound", "The world entry was not found.");
    internal static readonly Error WorldDocumentationFailed = new("World.DocumentationFailed", "Generating the world entry documentation failed.");

    // Asset
    internal static readonly Error AssetNameRequired = new("Asset.NameRequired", "The asset name is required.");
    internal static readonly Error AssetNameTooLong = new("Asset.NameTooLong", "The asset name must not exceed 100 characters.");
    internal static readonly Error AssetDescriptionTooLong = new("Asset.DescriptionTooLong", "The asset description must not exceed 4000 characters.");
    internal static readonly Error AssetRequirementsTooLong = new("Asset.RequirementsTooLong", "The asset requirements must not exceed 2000 characters.");
    internal static readonly Error AssetNotesTooLong = new("Asset.NotesTooLong", "The asset notes must not exceed 2000 characters.");
    internal static readonly Error AssetReferencesInvalid = new("Asset.ReferencesInvalid", "References must contain at most 20 entries of 1 to 500 characters each.");
    internal static readonly Error AssetNotFound = new("Asset.NotFound", "The asset was not found.");
    internal static readonly Error AssetDocumentationFailed = new("Asset.DocumentationFailed", "Generating the asset documentation failed.");

    // Documentation
    internal static readonly Error DocumentationFileNotRegistered = new("Documentation.FileNotRegistered", "The requested file is not registered for the project.");
    internal static readonly Error DocumentationFileReadFailed = new("Documentation.FileReadFailed", "The documentation file could not be read.");

    /// <summary>
    /// Creates a copy of the catalog entry carrying the given description
    /// instead of the default one, for failures whose detail message comes
    /// from the failing subsystem.
    /// </summary>
    /// <param name="error">The catalog entry whose code is reused.</param>
    /// <param name="description">The description of the actual failure.</param>
    /// <returns>A copy of the entry with the given description.</returns>
    internal static Error WithDescription(this Error error, string description)
    {
        return new Error(error.Code, description);
    }
}
