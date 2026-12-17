using System.Windows;

namespace Steam2Launcher;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (s, args) =>
        {
            System.Windows.MessageBox.Show(
                "Непредвиденная ошибка: " + args.Exception.Message,
                "Steam2 Лаунчер", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
    }
}
