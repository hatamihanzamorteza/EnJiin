using GameStudio.Domain;

namespace GameStudio.Contracts;

/// <summary>
/// The wire representation of a directional relationship between two
/// characters. The relationship describes only how the source character
/// relates to the target character.
/// </summary>
/// <param name="Id">The unique identifier of the relationship.</param>
/// <param name="ProjectId">The identifier of the owning project.</param>
/// <param name="SourceCharacterId">The character whose perspective is described.</param>
/// <param name="TargetCharacterId">The character being related to.</param>
/// <param name="Type">The nature of the bond from the source to the target.</param>
/// <param name="Sentiment">The emotional tone from the source towards the target.</param>
/// <param name="SourcePerspective">How the source character sees the target.</param>
/// <param name="CreatedUtc">The UTC time at which the relationship was created.</param>
/// <param name="ModifiedUtc">The UTC time of the last modification.</param>
public sealed record RelationshipResponse(
    Guid Id,
    Guid ProjectId,
    Guid SourceCharacterId,
    Guid TargetCharacterId,
    RelationshipType Type,
    RelationshipSentiment Sentiment,
    string SourcePerspective,
    DateTimeOffset CreatedUtc,
    DateTimeOffset ModifiedUtc);
