using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MBExtreme.Core.Recording;

namespace MBExtreme.UI.Pages;

/// <summary>
/// MB Link simples: começa perguntando "PC do jogo ou PC da live?", sugere a qualidade pela conexão deste PC
/// e mostra uma janelinha "Enviando para PC-LIVE · 40 Mbps · tudo certo" enquanto envia.
/// </summary>
public sealed partial class StudioPage
{
    private Window? _linkMini;

    /// <summary>Primeira pergunta do MB Link: este PC manda (o do jogo) ou recebe (o da live)?</summary>
    private void OpenLinkChooser()
    {
        if (_linkHost is not null) { OpenLinkSender(); return; }   // já está enviando: vai direto ao envio
        Action? next = null;
        var panel = new StackPanel();
        panel.Children.Add(Muted("Live com 2 PCs: um PC roda o jogo e manda a imagem pelo cabo de rede; o outro faz a live. Qual é este?", 12));
        var row = new UniformGrid { Columns = 2, Margin = new Thickness(0, 12, 0, 0) };
        row.Children.Add(ChoiceButton("🎮  PC do jogo", "Este PC manda a imagem e o som.", () => next = OpenLinkSender));
        row.Children.Add(ChoiceButton("📡  PC da live", "Este PC recebe e faz a live.", () => next = AddLinkToScene));
        panel.Children.Add(row);
        ShowEditor("Este é o PC do jogo ou o PC da live?", panel, () => next?.Invoke(), 560);

        Button ChoiceButton(string title, string text, Action pick)
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold });
            content.Children.Add(new TextBlock { Text = text, FontSize = 11.5, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            var b = new Button { Content = content, Style = (Style)FindResource("GhostButton"), Margin = new Thickness(4), Padding = new Thickness(14, 12, 14, 12), HorizontalContentAlignment = HorizontalAlignment.Left };
            b.Click += (_, _) => { pick(); Window.GetWindow(b)?.Close(); };
            return b;
        }
    }

    /// <summary>Linha da qualidade sugerida (estimativa pela velocidade da placa de rede) com botão para usar.</summary>
    private UIElement LinkSuggestion(Action rebuild)
    {
        var link = LinkQuality.Current();
        int suggested = LinkQuality.Suggest(link);
        string[] names = { "Leve", "Equilibrada", "Máxima" };
        var panel = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
        var line = new WrapPanel();
        line.Children.Add(new TextBlock
        {
            Text = $"{LinkQuality.Describe(link)}: sugiro a {names[suggested]} ({MbLink.Qualities[suggested]} Mbps).  ",
            FontSize = 11.5, Foreground = Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        });
        if (_s.StudioLinkMbps != MbLink.Qualities[suggested])
        {
            var use = SmallButton("Usar a sugestão", (_, _) => { _s.StudioLinkMbps = MbLink.Qualities[suggested]; _s.Save(); rebuild(); });
            use.Padding = new Thickness(8, 2, 8, 2);
            use.FontSize = 11.5;
            line.Children.Add(use);
        }
        panel.Children.Add(line);
        if (LinkQuality.Advice(link) is { } advice) panel.Children.Add(Muted(advice, 11));
        return panel;
    }

    /// <summary>Janelinha sempre por cima enquanto o MB Link envia; some ao parar.</summary>
    private void ShowLinkMini()
    {
        if (_linkMini is not null) return;
        var text = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var dot = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Brush("OkBrush"), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var stop = new Button { Content = "Parar", Style = (Style)FindResource("GhostButton"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(10, 0, 0, 0), FontSize = 11.5 };
        var row = new DockPanel { Margin = new Thickness(12, 8, 10, 8) };
        DockPanel.SetDock(stop, Dock.Right);
        row.Children.Add(stop);
        row.Children.Add(dot);
        row.Children.Add(text);
        var window = new Window
        {
            Title = "MB Link", WindowStyle = WindowStyle.ToolWindow, Topmost = true, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight, Background = Brush("BgBrush"), Foreground = Brush("TextBrush"),
            BorderBrush = Brush("AccentBrush"), BorderThickness = new Thickness(1), Content = row,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        window.Left = SystemParameters.WorkArea.Right - 420;
        window.Top = SystemParameters.WorkArea.Top + 20;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        void Update()
        {
            if (_linkReceiver is null) { text.Text = "MB Link ligado · esperando o PC da live"; dot.Fill = Brush("WarnBrush"); return; }
            var p = _studio.Session.Progress;
            text.Text = LinkQuality.SendingLine(_linkReceiverName ?? _linkReceiver.ToString(), p.BitrateKbps, p.Speed, _studio.IsRunning);
            dot.Fill = Brush(_studio.IsRunning && p.Speed is > 0 and < 0.9 ? "WarnBrush" : "OkBrush");
        }
        timer.Tick += (_, _) => Update();
        stop.Click += async (_, _) => await StopLinkAsync();
        window.Closed += (_, _) => { timer.Stop(); _linkMini = null; };
        Update();
        timer.Start();
        _linkMini = window;
        window.Show();
    }

    private void CloseLinkMini() => _linkMini?.Close();
}
