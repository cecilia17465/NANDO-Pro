using System.Windows;
using System.Windows.Controls;
using NandoPro.Core;

namespace NandoPro.Dialogs;

/// <summary>
/// Programmer settings dialog. Mirrors the Qt "Programmer Settings" dialog, which
/// lists the serial ports together with their description and holds the flash
/// operation switches.
/// </summary>
public partial class ProgrammerSettingsDialog : Window
{
    private readonly AppSettings _settings;

    public ProgrammerSettingsDialog(AppSettings settings)
    {
        InitializeComponent();

        _settings = settings;

        PortComboBox.ItemsSource = NandoSerial.GetPorts();
        PortComboBox.Text = settings.PortName;

        EnableHwEccCheck.IsChecked = settings.EnableHwEcc;
        SkipBadBlocksCheck.IsChecked = settings.SkipBadBlocks;
        IncludeSpareAreaCheck.IsChecked = settings.IncludeSpareArea;
        AlertCheck.IsChecked = settings.EnableAlert;
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (GetPortName().Length == 0)
        {
            MessageBox.Show(this, "Select a serial port.", "NANDO",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            PortComboBox.Focus();
            return;
        }

        DialogResult = true;
    }

    /// <summary>Writes the dialog values back into the settings object.</summary>
    public void ApplyTo(AppSettings settings)
    {
        settings.PortName = GetPortName();
        settings.EnableHwEcc = EnableHwEccCheck.IsChecked == true;
        settings.SkipBadBlocks = SkipBadBlocksCheck.IsChecked == true;
        settings.IncludeSpareArea = IncludeSpareAreaCheck.IsChecked == true;
        settings.EnableAlert = AlertCheck.IsChecked == true;
    }

    private string GetPortName()
    {
        if (PortComboBox.SelectedItem is SerialPortInfo info)
        {
            return info.Name;
        }

        var text = (PortComboBox.Text ?? string.Empty).Trim();
        if (text.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
        {
            var colon = text.IndexOf(':');
            return (colon < 0 ? text : text[..colon]).Trim();
        }

        return text;
    }
}
