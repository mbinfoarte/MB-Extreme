namespace MBExtreme.Core.Windows;

/// <summary>Fecha e reabre o Explorador (barra de tarefas, Iniciar e pastas) para um ajuste valer na hora.</summary>
public static class ExplorerRestart
{
    public static bool Run()
    {
        if (!OperatingSystem.IsWindows()) return false;
        Shell.Run("taskkill.exe", "/F", "/IM", "explorer.exe");
        Thread.Sleep(1500);
        if (System.Diagnostics.Process.GetProcessesByName("explorer").Length > 0) return true;   // o Windows já reabriu sozinho
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }
}
