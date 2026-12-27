using System.Windows.Controls;
using AllInOne.Presentation.ViewModels;

namespace AllInOne.Presentation.Views;

public partial class ProfilesView : UserControl
{
    public ProfilesView()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is ProfilesViewModel vm)
        {
            vm.LoadProfilesCommand.Execute(null);
        }
    }
}
