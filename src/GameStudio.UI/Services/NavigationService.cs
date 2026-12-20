using GameStudio.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GameStudio.UI.Services;

/// <summary>
/// Resolves page view models from the service provider and pushes them to
/// subscribers such as the shell view model. The outgoing page is disposed
/// when it implements <see cref="IDisposable"/>.
/// </summary>
public sealed class NavigationService : INavigationService
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>Initializes a new instance of the <see cref="NavigationService"/> class.</summary>
    /// <param name="serviceProvider">The provider that resolves page view models.</param>
    public NavigationService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
    }

    /// <inheritdoc />
    public ViewModelBase? Current { get; private set; }

    /// <inheritdoc />
    public event EventHandler<ViewModelBase>? CurrentChanged;

    /// <inheritdoc />
    public void NavigateTo<TViewModel>()
        where TViewModel : ViewModelBase
    {
        NavigateTo(typeof(TViewModel));
    }

    /// <inheritdoc />
    public void NavigateTo(Type viewModelType)
    {
        ArgumentNullException.ThrowIfNull(viewModelType);

        if (!typeof(ViewModelBase).IsAssignableFrom(viewModelType))
        {
            throw new ArgumentException($"'{viewModelType.FullName}' is not a page view model.", nameof(viewModelType));
        }

        if (Current is IDisposable disposable)
        {
            disposable.Dispose();
        }

        var viewModel = (ViewModelBase)_serviceProvider.GetRequiredService(viewModelType);
        Current = viewModel;
        CurrentChanged?.Invoke(this, viewModel);
    }
}
