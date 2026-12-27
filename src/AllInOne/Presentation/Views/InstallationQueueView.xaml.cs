using System.Windows.Controls;
using AllInOne.Presentation.ViewModels;

namespace AllInOne.Presentation.Views;

public partial class InstallationQueueView : UserControl
{
    public InstallationQueueView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is InstallationQueueViewModel vm)
        {
            vm.LoadQueueCommand.Execute(null);
        }
    }

    private void OnUnloaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is InstallationQueueViewModel vm)
        {
            vm.Unsubscribe();
        }
    }
}
