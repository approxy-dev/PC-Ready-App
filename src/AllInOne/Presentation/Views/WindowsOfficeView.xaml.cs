using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace AllInOne.Presentation.Views;

public partial class WindowsOfficeView : UserControl
{
    public WindowsOfficeView()
    {
        InitializeComponent();
    }

    private void OnHyperlinkNavigate(object sender, RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch {}
        e.Handled = true;
    }
}
