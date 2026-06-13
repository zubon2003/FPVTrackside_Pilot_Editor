using System.Windows;
using System.Windows.Threading;

namespace PilotEditor
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnDispatcherUnhandledException;
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show("エラーが発生しました:\n" + e.Exception.Message,
                "FPVTrackside Pilot Editor", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
