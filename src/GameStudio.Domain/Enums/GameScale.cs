namespace GameStudio.Domain;

/// <summary>
/// Classifies the overall size and scope of a game production.
/// </summary>
public enum GameScale
{
    /// <summary>Small indie production with a tiny team and budget.</summary>
    SmallIndie,

    /// <summary>Mid-sized production with a moderate team.</summary>
    Medium,

    /// <summary>Large production with dedicated departments.</summary>
    Large,

    /// <summary>Blockbuster production with maximum staffing and budget.</summary>
    Aaa
}
