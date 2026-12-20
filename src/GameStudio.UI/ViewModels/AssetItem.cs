using GameStudio.Application;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One row of the assets page: wraps an <see cref="AssetDto"/> with
/// display-ready text.
/// </summary>
public sealed class AssetItem
{
    /// <summary>Initializes a new instance of the <see cref="AssetItem"/> class.</summary>
    /// <param name="asset">The wrapped asset.</param>
    public AssetItem(AssetDto asset)
    {
        Dto = asset;
    }

    /// <summary>Gets the wrapped asset.</summary>
    public AssetDto Dto { get; }

    /// <summary>Gets the asset identifier.</summary>
    public Guid AssetId => Dto.Id;

    /// <summary>Gets the display name of the asset.</summary>
    public string Name => Dto.Name;

    /// <summary>Gets the display text of the category.</summary>
    public string CategoryText => EnumText.AssetCategoryName(Dto.Category);

    /// <summary>Gets the display text of the lifecycle status.</summary>
    public string StatusText => EnumText.AssetStatusName(Dto.Status);

    /// <summary>Gets the description of the asset.</summary>
    public string Description => Dto.Description;
}
