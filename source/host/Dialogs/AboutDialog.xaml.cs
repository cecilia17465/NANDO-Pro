using System.Windows;

namespace NandoPro.Dialogs;

/// <summary>About box showing the version and the license of the tool.</summary>
public partial class AboutDialog : Window
{
    public AboutDialog()
    {
        InitializeComponent();
        VersionLabel.Text = App.Version;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
