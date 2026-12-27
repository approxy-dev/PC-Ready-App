using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AllInOne.Presentation.Themes;

namespace AllInOne.Presentation.Controls;

public partial class SidebarNav : UserControl
{
    private Button? _activeButton;

    public event Action<string>? NavigationRequested;

    public SidebarNav()
    {
        InitializeComponent();
    }

    public void SetActiveNav(string tag)
    {
        foreach (var child in NavItems.Children)
        {
            if (child is Button btn && btn.Tag is string t && t == tag)
            {
                ActivateButton(btn);
                break;
            }
        }
    }

    public void UpdateThemeLabel(bool dark)
    {
        ThemeLabel.Text = dark ? "Theme: Dark" : "Theme: Light";
    }

    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string tag)
        {
            ActivateButton(button);
            NavigationRequested?.Invoke(tag);
        }
    }

    private void ActivateButton(Button button)
    {
        if (_activeButton is not null)
        {
            _activeButton.Background = Brushes.Transparent;
            _activeButton.SetResourceReference(Control.ForegroundProperty, ResourceKeys.TextPrimaryBrush);
        }

        _activeButton = button;
        button.SetResourceReference(Control.BackgroundProperty, ResourceKeys.ActiveNavBrush);
        button.SetResourceReference(Control.ForegroundProperty, ResourceKeys.AccentBrush);
    }
}
