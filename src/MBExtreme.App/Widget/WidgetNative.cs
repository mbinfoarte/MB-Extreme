using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using MBExtreme.Core.Settings;

namespace MBExtreme.UI.Widget;

/// <summary>O que o widget pergunta ao Windows: barra de tarefas, monitores, janela da frente e ordem das janelas.</summary>
internal static class WidgetNative
{
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    internal delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(IntPtr hook);

    internal const uint EventForeground = 0x0003;
    private const int GwlStyle = -16, GwlExStyle = -20, WsCaption = 0x00C00000, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoZOrder = 0x4, SwpNoActivate = 0x10;
    internal static readonly IntPtr TopMost = new(-1), Bottom = new(1);

    private static ScreenRect From(RECT r) => new(r.Left, r.Top, r.Right, r.Bottom);

    internal static ScreenRect? Rect(IntPtr hwnd) => hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var r) ? From(r) : null;

    internal static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    internal static IntPtr MonitorOf(IntPtr hwnd) => MonitorFromWindow(hwnd, 2);

    internal static (ScreenRect Full, ScreenRect Work)? Monitor(IntPtr monitor)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) ? (From(info.Monitor), From(info.Work)) : null;
    }

    /// <summary>Clicar no widget não tira o foco do jogo ou da janela em uso, e ele não aparece no Alt+Tab.</summary>
    internal static void NoFocus(IntPtr hwnd) => SetWindowLong(hwnd, GwlExStyle, GetWindowLong(hwnd, GwlExStyle) | WsExToolWindow | WsExNoActivate);

    internal static void Move(IntPtr hwnd, double x, double y, IntPtr? order) =>
        SetWindowPos(hwnd, order ?? IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y), 0, 0, SwpNoSize | SwpNoActivate | (order is null ? SwpNoZOrder : 0));

    internal static void Order(IntPtr hwnd, IntPtr order) => SetWindowPos(hwnd, order, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);

    internal static IntPtr FindTaskbar() => FindWindow("Shell_TrayWnd", null);

    /// <summary>Área de trabalho em primeiro plano (clicou nela ou Win+D).</summary>
    internal static bool IsDesktop(IntPtr hwnd) => ClassOf(hwnd) is "Progman" or "WorkerW";

    /// <summary>Jogo ou vídeo em tela cheia. Janela maximizada comum e as partes do Windows (Iniciar, Alt+Tab) não contam.</summary>
    internal static bool IsFullscreen(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;
        if (IsZoomed(hwnd) && (GetWindowLong(hwnd, GwlStyle) & WsCaption) == WsCaption) return false;
        if (ClassOf(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow"
            or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "ForegroundStaging" or "TaskListThumbnailWnd") return false;
        return Rect(hwnd) is { } r && Monitor(MonitorOf(hwnd)) is { } m && WidgetLayout.Covers(r, m.Full);
    }

    /// <summary>Por que a última leitura da barra falhou (para o registro das fotos automáticas).</summary>
    internal static string? LastError { get; private set; }

    /// <summary>Começo da área do relógio e os botões da barra de tarefas. Só leitura; roda fora da tela principal do programa.</summary>
    internal static (double TrayLeft, List<(double Left, double Right)> Buttons)? ReadTaskbar(IntPtr bar)
    {
        if (Rect(bar) is not { } b) return null;
        double tray = Rect(FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null)) is { Width: > 0 } t ? t.Left : b.Right;
        var buttons = new List<(double Left, double Right)>();
        try
        {
            // fora do cache: pego dentro dele, o elemento vem sem ligação com a janela e a busca dá erro
            var root = AutomationElement.FromHandle(bar);
            var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.ClassNameProperty);
            using (cache.Activate())
            {
                var what = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, what))
                {
                    var r = e.Cached.BoundingRectangle;
                    if (r.IsEmpty || r.Width <= 0 || double.IsInfinity(r.Width) || r.Width > b.Width / 2) continue;
                    if ((e.Cached.ClassName ?? "").StartsWith("SystemTray.", StringComparison.Ordinal)) tray = Math.Min(tray, r.Left);
                    else buttons.Add((r.Left, r.Right));
                }
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or ExternalException or ArgumentException or TimeoutException or UnauthorizedAccessException)
        {
            LastError = $"{ex.GetType().Name}: {ex.Message}";
            return null;
        }
        LastError = buttons.Count == 0 ? "nenhum botão encontrado" : null;
        return buttons.Count == 0 ? null : (tray, buttons);   // toda barra tem pelo menos o Iniciar: vazio é leitura que falhou
    }

    internal static bool LightTaskbar()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return false; }
    }
}
