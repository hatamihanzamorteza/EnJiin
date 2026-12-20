using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The command to update the perspective carried by an existing directional
/// relationship. All fields are required and replace the current values.
/// </summary>
/// <param name="Type">The new nature of the bond from the source to the target.</param>
/// <param name="Sentiment">The new emotional tone from the source towards the target.</param>
/// <param name="SourcePerspective">The new perspective text; required, at most 2000 characters.</param>
public sealed record UpdateRelationshipCommand(
    RelationshipType Type,
    RelationshipSentiment Sentiment,
    string SourcePerspective);
