namespace AllInOne.Presentation.Navigation;

public interface INavigationService
{
    Type? CurrentViewType { get; }
    event Action<Type>? ViewChanged;
    event Action<object?>? ViewNavigated;
    void RegisterMapping<TViewModel, TView>() where TViewModel : class where TView : System.Windows.Controls.UserControl;
    void NavigateTo<TViewModel>() where TViewModel : class;
    void NavigateTo(Type viewModelType);
}
