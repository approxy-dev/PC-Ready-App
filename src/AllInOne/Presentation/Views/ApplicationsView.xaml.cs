using System.Windows.Controls;
using AllInOne.Presentation.ViewModels;

namespace AllInOne.Presentation.Views;

public partial class ApplicationsView : UserControl
{
    public ApplicationsView()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        try
        {
            if (DataContext is ApplicationsViewModel vm)
            {
                await vm.LoadCatalogCommand.ExecuteAsync(null);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ApplicationsView.OnLoaded error: {ex.Message}");
        }
    }

    private void Button_Click(object sender, System.Windows.RoutedEventArgs e)
    {

    }
}
