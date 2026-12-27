using System.Windows.Controls;
using AllInOne.Presentation.ViewModels;

namespace AllInOne.Presentation.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        try
        {
            if (DataContext is DashboardViewModel vm)
            {
                await vm.LoadSystemInfoCommand.ExecuteAsync(null);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"DashboardView.OnLoaded error: {ex.Message}");
        }
    }
}
