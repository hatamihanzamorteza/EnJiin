namespace GameStudio.Domain;

/// <summary>
/// A platform a game project targets.
/// </summary>
public enum Platform
{
    /// <summary>Microsoft Windows desktop.</summary>
    Windows,

    /// <summary>Linux desktop.</summary>
    Linux,

    /// <summary>Apple macOS desktop.</summary>
    MacOS,

    /// <summary>Sony PlayStation consoles.</summary>
    PlayStation,

    /// <summary>Microsoft Xbox consoles.</summary>
    Xbox,

    /// <summary>Nintendo Switch consoles.</summary>
    NintendoSwitch,

    /// <summary>Mobile devices (iOS and Android).</summary>
    Mobile,

    /// <summary>Web browsers.</summary>
    Web
}
