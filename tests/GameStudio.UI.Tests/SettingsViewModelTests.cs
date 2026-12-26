using GameStudio.Application;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// Tests of the settings page: loading, persisting, secret handling and
/// applying the theme.
/// </summary>
public sealed class SettingsViewModelTests
{
    [Fact]
    public async Task Load_ReadsSettingsAndStoredConnectionString()
    {
        InMemorySettingsService settingsService = new(new AppSettings(
            "old_root",
            DatabaseMode.External,
            AppSettings.ExternalDatabaseSecretKeyName,
            IThemeService.SystemMode,
            AppSettings.DefaultUpdateChannel,
            FirstRunCompleted: true));
        InMemorySecretStore secretStore = new();
        await secretStore.SaveAsync(AppSettings.ExternalDatabaseSecretKeyName, "Host=db;Username=u;Password=p");
        FakeThemeService themeService = new();
        SettingsViewModel viewModel = new(settingsService, themeService, secretStore);

        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("old_root", viewModel.WorkspaceRoot);
        Assert.Equal(SettingsViewModel.DatabaseModeNames.External, viewModel.DatabaseMode);
        Assert.Equal("Host=db;Username=u;Password=p", viewModel.ExternalConnectionString);
        Assert.Equal(IThemeService.SystemMode, viewModel.ThemeMode);
    }

    [Fact]
    public async Task Save_PersistsSettingsStoresSecretAndAppliesTheme()
    {
        InMemorySettingsService settingsService = new(new AppSettings(
            "old_root",
            DatabaseMode.Managed,
            AppSettings.ExternalDatabaseSecretKeyName,
            IThemeService.SystemMode,
            AppSettings.DefaultUpdateChannel,
            FirstRunCompleted: true));
        InMemorySecretStore secretStore = new();
        FakeThemeService themeService = new();
        SettingsViewModel viewModel = new(settingsService, themeService, secretStore);
        await viewModel.LoadAsync(CancellationToken.None);

        viewModel.WorkspaceRoot = " new_root ";
        viewModel.DatabaseMode = SettingsViewModel.DatabaseModeNames.External;
        viewModel.ExternalConnectionString = " Host=db ";
        viewModel.ThemeMode = IThemeService.DarkMode;
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.NotNull(settingsService.Saved);
        Assert.Equal("new_root", settingsService.Saved.WorkspaceRoot);
        Assert.Equal(DatabaseMode.External, settingsService.Saved.DatabaseMode);
        Assert.Equal(IThemeService.DarkMode, settingsService.Saved.ThemeMode);
        Assert.Equal(IThemeService.DarkMode, themeService.Current);
        Assert.Contains(AppSettings.ExternalDatabaseSecretKeyName, secretStore.SavedKeys);
        Assert.Equal("Host=db", await secretStore.LoadAsync(AppSettings.ExternalDatabaseSecretKeyName));
        Assert.Equal("Settings saved.", viewModel.StatusMessage);
    }

    [Fact]
    public async Task Save_KeepsStoredSecretWhenExternalFieldIsBlank()
    {
        InMemorySettingsService settingsService = new(new AppSettings(
            "root",
            DatabaseMode.External,
            AppSettings.ExternalDatabaseSecretKeyName,
            IThemeService.SystemMode,
            AppSettings.DefaultUpdateChannel,
            FirstRunCompleted: true));
        InMemorySecretStore secretStore = new();
        await secretStore.SaveAsync(AppSettings.ExternalDatabaseSecretKeyName, "Host=db;Password=p");
        SettingsViewModel viewModel = new(settingsService, new FakeThemeService(), secretStore);
        await viewModel.LoadAsync(CancellationToken.None);

        viewModel.ExternalConnectionString = "   ";
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Host=db;Password=p", await secretStore.LoadAsync(AppSettings.ExternalDatabaseSecretKeyName));
    }
}
