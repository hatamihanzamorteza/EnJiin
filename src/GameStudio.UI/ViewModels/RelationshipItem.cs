using GameStudio.Application;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One row of the relationships list: wraps a <see cref="RelationshipDto"/>
/// with the resolved character names.
/// </summary>
public sealed class RelationshipItem
{
    /// <summary>Initializes a new instance of the <see cref="RelationshipItem"/> class.</summary>
    /// <param name="relationship">The wrapped relationship.</param>
    /// <param name="sourceName">The name of the source character.</param>
    /// <param name="targetName">The name of the target character.</param>
    public RelationshipItem(RelationshipDto relationship, string sourceName, string targetName)
    {
        Dto = relationship;
        RelationshipText = $"{sourceName} → {targetName}";
    }

    /// <summary>Gets the wrapped relationship.</summary>
    public RelationshipDto Dto { get; }

    /// <summary>Gets the direction display text, for example "Aria → Balen".</summary>
    public string RelationshipText { get; }

    /// <summary>Gets the display text of the relationship type.</summary>
    public string TypeText => EnumText.RelationshipTypeName(Dto.Type);

    /// <summary>Gets the display text of the sentiment.</summary>
    public string SentimentText => EnumText.Sentiment(Dto.Sentiment);

    /// <summary>Gets the perspective of the source character on the target.</summary>
    public string Perspective => Dto.SourcePerspective;
}
