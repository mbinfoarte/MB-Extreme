using System.Windows;

namespace MBExtreme.Installer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // fotos da janela para conferir a versão: não instala nada
        if (e.Args is ["--fotos", var folder])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            InstallerWindow.SavePhotos(folder);
            Shutdown();
            return;
        }
        new InstallerWindow().Show();
    }
}
