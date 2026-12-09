using System.Windows;
using System.Windows.Threading;

namespace MBExtreme.UI.Controls;

/// <summary>
/// Relógio único das animações desenhadas (roda do Painel e dos Drivers, anel da nota, benchmark, mapa da rede).
/// Bate 30 vezes por segundo com prioridade baixa: cliques, teclado e a abertura das telas sempre vêm antes.
/// Só começa a bater um segundo depois de a janela abrir, e cada controle para de redesenhar quando não está à vista.
/// </summary>
internal static class AnimClock
{
    private const int FrameMs = 33;
    private static readonly DispatcherTimer Timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(FrameMs) };
    private static readonly DispatcherTimer Fallback = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(4) };
    private static readonly List<Action> Subscribers = new();
    private static bool _ready;

    static AnimClock()
    {
        Timer.Tick += (_, _) =>
        {
            foreach (var s in Subscribers.ToArray()) s();
        };
        // se a janela abrir escondida (bandeja), as animações liberam sozinhas depois de alguns segundos
        Fallback.Tick += (_, _) => MarkReady();
        Fallback.Start();
    }

    /// <summary>Chamado depois que a janela principal terminou de abrir.</summary>
    public static void MarkReady()
    {
        Fallback.Stop();
        if (_ready) return;
        _ready = true;
        Sync();
    }

    public static void Add(Action frame)
    {
        if (!Subscribers.Contains(frame)) Subscribers.Add(frame);
        Sync();
    }

    public static void Remove(Action frame)
    {
        Subscribers.Remove(frame);
        Sync();
    }

    private static void Sync() => Timer.IsEnabled = _ready && Subscribers.Count > 0;

    /// <summary>O controle está à vista: visível, numa janela aberta e não minimizada.</summary>
    public static bool Shown(FrameworkElement e) =>
        e.IsVisible && Window.GetWindow(e) is { IsVisible: true } w && w.WindowState != WindowState.Minimized;
}
