namespace GameStudio.Domain;

/// <summary>
/// The visual style a game project pursues.
/// </summary>
public enum VisualStyle
{
    /// <summary>Photorealistic rendering.</summary>
    Realistic,

    /// <summary>Stylized rendering with deliberate artistic distortion.</summary>
    Stylized,

    /// <summary>Cartoon-like rendering with flat or bold shading.</summary>
    Cartoon,

    /// <summary>Pixel art presentation.</summary>
    PixelArt,

    /// <summary>Low-poly geometry presentation.</summary>
    LowPoly,

    /// <summary>A visual style not covered by the predefined values.</summary>
    Other
}
