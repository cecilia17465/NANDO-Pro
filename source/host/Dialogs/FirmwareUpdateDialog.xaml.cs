using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace NandoPro.Dialogs;

/// <summary>
/// Asks for the firmware update file. The Qt dialog only collected a path; the
/// existence and size of the file are checked by the programmer code.
/// </summary>
public partial class FirmwareUpdateDialog : Window
{
    public FirmwareUpdateDialog()
    {
        InitializeComponent();
    }

    /// <summary>Path selected by the user.</summary>
    public string FilePath => PathBox.Text.Trim();

    private void OnSelectClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select firmware update file",
            Filter = "Binary Files (*.bin)|*.bin|All Files (*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            PathBox.Text = dialog.FileName;
        }
    }

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        var path = FilePath;
        if (path.Length == 0)
        {
            MessageBox.Show(this, "Select a firmware update file.", "NANDO",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!File.Exists(path))
        {
            MessageBox.Show(this, $"File {path} does not exist.", "NANDO",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }
}
