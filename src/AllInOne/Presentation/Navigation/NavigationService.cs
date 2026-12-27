using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace AllInOne.Presentation.Navigation;

public sealed class NavigationService : INavigationService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly Dictionary<Type, Type> _viewModelToViewMap = new();

    public Type? CurrentViewType { get; private set; }
    public event Action<Type>? ViewChanged;
    public event Action<object?>? ViewNavigated;

    public NavigationService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public void RegisterMapping<TViewModel, TView>() where TViewModel : class where TView : UserControl
    {
        if (_viewModelToViewMap.ContainsKey(typeof(TViewModel)))
            throw new InvalidOperationException($"Mapping already exists for {typeof(TViewModel).Name}");
        _viewModelToViewMap[typeof(TViewModel)] = typeof(TView);
    }

    public void NavigateTo<TViewModel>() where TViewModel : class
    {
        NavigateTo(typeof(TViewModel));
    }

    public void NavigateTo(Type viewModelType)
    {
        if (!_viewModelToViewMap.TryGetValue(viewModelType, out var viewType))
            throw new InvalidOperationException($"No view registered for {viewModelType.Name}");

        var vm = _serviceProvider.GetRequiredService(viewModelType);
        UserControl view;
        // Prefer DI if view is registered, else Activator
        try { view = (UserControl)_serviceProvider.GetRequiredService(viewType); }
        catch { view = (UserControl)Activator.CreateInstance(viewType)!; }
        view.DataContext = vm;

        CurrentViewType = viewType;
        // ensure on UI thread
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(() => { ViewChanged?.Invoke(viewType); ViewNavigated?.Invoke(view); });
        }
        else
        {
            ViewChanged?.Invoke(viewType);
            ViewNavigated?.Invoke(view);
        }
    }
}
