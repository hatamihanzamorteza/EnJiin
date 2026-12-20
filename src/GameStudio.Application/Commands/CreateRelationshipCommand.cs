using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The command to define a new directional relationship between two
/// characters of a project.
/// </summary>
/// <param name="SourceCharacterId">The character whose perspective is described; must differ from the target.</param>
/// <param name="TargetCharacterId">The character being related to; must differ from the source.</param>
/// <param name="Type">The nature of the bond from the source to the target.</param>
/// <param name="Sentiment">The emotional tone from the source towards the target.</param>
/// <param name="SourcePerspective">How the source character sees the target; required, at most 2000 characters.</param>
public sealed record CreateRelationshipCommand(
    Guid SourceCharacterId,
    Guid TargetCharacterId,
    RelationshipType Type,
    RelationshipSentiment Sentiment,
    string SourcePerspective);
