using System.Collections.Concurrent;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using GameStudio.UI.ViewModels;

namespace GameStudio.UI;

/// <summary>
/// Maps view models to views by naming convention:
/// <c>GameStudio.UI.ViewModels.FooViewModel</c> resolves to
/// <c>GameStudio.UI.Views.FooView</c> — including step, dialog and item view
/// models. View types are cached; unknown view models render their
/// <c>ToString</c> value. The host registers an instance in its
/// <c>Application.DataTemplates</c>.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private const string ViewModelNamespace = "GameStudio.UI.ViewModels";
    private const string ViewNamespace = "GameStudio.UI.Views";
    private const string ViewModelSuffix = "ViewModel";
    private const string ViewSuffix = "View";

    private readonly ConcurrentDictionary<Type, Type?> _viewTypeCache = new();

    /// <summary>Builds the view of the specified view model.</summary>
    /// <param name="param">The view model to build a view for.</param>
    /// <returns>The view, or a text block with the view model's ToString value.</returns>
    public Control? Build(object? param)
    {
        if (param is null)
        {
            return new TextBlock { Text = string.Empty };
        }

        var viewType = _viewTypeCache.GetOrAdd(param.GetType(), ResolveViewType);
        if (viewType is null)
        {
            return new TextBlock { Text = param.ToString() };
        }

        return (Control)Activator.CreateInstance(viewType)!;
    }

    /// <summary>Determines whether this locator handles the specified data.</summary>
    /// <param name="data">The data to test.</param>
    /// <returns>True when the data is a view model of this library.</returns>
    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }

    private static Type? ResolveViewType(Type viewModelType)
    {
        var fullName = viewModelType.FullName;
        if (fullName is null
            || !fullName.StartsWith(ViewModelNamespace + ".", StringComparison.Ordinal)
            || !fullName.EndsWith(ViewModelSuffix, StringComparison.Ordinal))
        {
            return null;
        }

        var viewTypeName = ViewNamespace + "." + fullName[(ViewModelNamespace.Length + 1)..^ViewModelSuffix.Length] + ViewSuffix;
        return typeof(ViewLocator).Assembly.GetType(viewTypeName);
    }
}
