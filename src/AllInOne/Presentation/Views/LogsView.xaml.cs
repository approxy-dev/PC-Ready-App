using System.Windows.Controls;
using AllInOne.Presentation.ViewModels;

namespace AllInOne.Presentation.Views;

public partial class LogsView : UserControl
{
    public LogsView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is LogsViewModel vm)
        {
            vm.LoadLogsCommand.Execute(null);
        }
    }
}
