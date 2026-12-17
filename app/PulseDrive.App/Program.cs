using System;
using System.Windows;

namespace PulseDrive.App
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application application = new Application();
            application.ShutdownMode = ShutdownMode.OnMainWindowClose;
            application.Run(new MainWindow());
        }
    }
}
