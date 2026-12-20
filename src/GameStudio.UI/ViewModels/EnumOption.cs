namespace GameStudio.UI.ViewModels;

/// <summary>A display option that pairs an enum value with a human-readable name.</summary>
/// <typeparam name="TEnum">The enum type of the value.</typeparam>
/// <param name="Value">The enum value.</param>
/// <param name="DisplayName">The human-readable display name.</param>
public sealed record EnumOption<TEnum>(TEnum Value, string DisplayName)
    where TEnum : struct, Enum;
