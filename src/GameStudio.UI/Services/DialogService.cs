using Avalonia.Controls;
using GameStudio.UI.ViewModels;
using GameStudio.UI.Views;
using Microsoft.Extensions.DependencyInjection;

namespace GameStudio.UI.Services;

/// <summary>
/// Shows modal dialogs resolved from the service provider. Dialog windows
/// stay dumb: this service sets the DataContext, forwards the view model's
/// close request to <see cref="Window.Close(bool)"/> and awaits the result.
/// </summary>
public sealed class DialogService : IDialogService
{
    private const string OwnerNotConfigured = "The dialog owner window is not configured. Call SetOwnerResolver during host startup.";

    private readonly IServiceProvider _serviceProvider;
    private Func<Window>? _ownerResolver;

    /// <summary>Initializes a new instance of the <see cref="DialogService"/> class.</summary>
    /// <param name="serviceProvider">The provider that resolves dialog windows.</param>
    public DialogService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
    }

    /// <inheritdoc />
    public void SetOwnerResolver(Func<Window> ownerResolver)
    {
        _ownerResolver = ownerResolver ?? throw new ArgumentNullException(nameof(ownerResolver));
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(string title, string message)
    {
        var viewModel = new ConfirmDialogViewModel(title, message);
        return await ShowDialogAsync<ConfirmDialog, ConfirmDialogViewModel>(viewModel);
    }

    /// <inheritdoc />
    public async Task ShowMessageAsync(string title, string message)
    {
        var viewModel = new MessageDialogViewModel(title, message);
        await ShowDialogAsync<MessageDialog, MessageDialogViewModel>(viewModel);
    }

    /// <inheritdoc />
    public async Task<bool> ShowDialogAsync<TDialogWindow, TDialogViewModel>(TDialogViewModel viewModel)
        where TDialogWindow : Window
        where TDialogViewModel : DialogViewModelBase
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        var owner = ResolveOwner();
        var window = _serviceProvider.GetRequiredService<TDialogWindow>();
        window.DataContext = viewModel;

        if (!string.IsNullOrEmpty(viewModel.Title))
        {
            window.Title = viewModel.Title;
        }

        void OnCloseRequested(object? sender, bool result) => window.Close(result);

        viewModel.CloseRequested += OnCloseRequested;
        try
        {
            return await window.ShowDialog<bool>(owner);
        }
        finally
        {
            viewModel.CloseRequested -= OnCloseRequested;
        }
    }

    private Window ResolveOwner()
    {
        return _ownerResolver is null
            ? throw new InvalidOperationException(OwnerNotConfigured)
            : _ownerResolver();
    }
}
