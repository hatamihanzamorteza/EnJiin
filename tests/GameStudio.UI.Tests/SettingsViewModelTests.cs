using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// Tests of the settings page: loading, persisting and applying the theme.
/// </summary>
public sealed class SettingsViewModelTests
{
    [Fact]
    public async Task Save_PersistsAndAppliesTheme()
    {
        InMemorySettingsService settingsService = new(new AppSettings(
            "old_root",
            "Host=localhost",
            ApplyMigrationsOnStartup: false,
            IThemeService.SystemMode));
        FakeThemeService themeService = new();
        SettingsViewModel viewModel = new(settingsService, themeService);

        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("old_root", viewModel.WorkspaceRoot);
        Assert.Equal(IThemeService.SystemMode, viewModel.ThemeMode);
        Assert.Equal(IThemeService.SystemMode, themeService.Current);

        viewModel.WorkspaceRoot = " new_root ";
        viewModel.ThemeMode = IThemeService.DarkMode;
        viewModel.SaveCommand.Execute(null);

        Assert.NotNull(settingsService.Saved);
        Assert.Equal("new_root", settingsService.Saved.WorkspaceRoot);
        Assert.Equal("Host=localhost", settingsService.Saved.ConnectionString);
        Assert.Equal(IThemeService.DarkMode, settingsService.Saved.ThemeMode);
        Assert.Equal(IThemeService.DarkMode, themeService.Current);
        Assert.Contains(IThemeService.DarkMode, themeService.AppliedModes);
        Assert.Equal("Settings saved.", viewModel.StatusMessage);
    }
}
