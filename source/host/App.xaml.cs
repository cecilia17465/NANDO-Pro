using System.Windows;
using System.Windows.Threading;

namespace NandoPro;

public partial class App : Application
{
    public const string Version = "3.5.0";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                MessageBox.Show(ex.Message, "NANDO Programmer", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        };
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "NANDO Programmer", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
