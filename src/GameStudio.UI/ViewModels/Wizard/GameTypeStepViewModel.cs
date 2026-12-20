using CommunityToolkit.Mvvm.ComponentModel;
using GameStudio.Domain;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The third wizard step: the primary genre and the camera perspective.
/// </summary>
public sealed partial class GameTypeStepViewModel : WizardStepViewModelBase
{
    /// <summary>Initializes a new instance of the <see cref="GameTypeStepViewModel"/> class.</summary>
    public GameTypeStepViewModel()
    {
        _selectedGenreOption = GenreOptions.First(option => option.Value == GameGenre.Rpg);
        _selectedPerspectiveOption = PerspectiveOptions.First(option => option.Value == CameraPerspective.ThirdPerson);
    }

    /// <summary>Gets the display title of the step.</summary>
    public override string StepTitle => "Game type";

    /// <summary>Gets the selectable genre options.</summary>
    public IReadOnlyList<EnumOption<GameGenre>> GenreOptions { get; } = EnumText.GenreOptions;

    /// <summary>Gets the selectable perspective options.</summary>
    public IReadOnlyList<EnumOption<CameraPerspective>> PerspectiveOptions { get; } = EnumText.PerspectiveOptions;

    /// <summary>Gets or sets the selected genre option.</summary>
    [ObservableProperty]
    private EnumOption<GameGenre>? _selectedGenreOption;

    /// <summary>Gets or sets the selected perspective option.</summary>
    [ObservableProperty]
    private EnumOption<CameraPerspective>? _selectedPerspectiveOption;

    /// <summary>Gets the selected genre.</summary>
    public GameGenre SelectedGenre => SelectedGenreOption?.Value ?? GameGenre.Rpg;

    /// <summary>Gets the selected camera perspective.</summary>
    public CameraPerspective SelectedPerspective => SelectedPerspectiveOption?.Value ?? CameraPerspective.ThirdPerson;

    /// <inheritdoc />
    public override void Reset()
    {
        SelectedGenreOption = GenreOptions.First(option => option.Value == GameGenre.Rpg);
        SelectedPerspectiveOption = PerspectiveOptions.First(option => option.Value == CameraPerspective.ThirdPerson);
    }
}
