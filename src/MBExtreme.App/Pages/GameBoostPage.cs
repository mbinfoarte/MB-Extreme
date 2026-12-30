using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Games;

namespace MBExtreme.UI.Pages;

/// <summary>Modo Jogo: a pessoa escolhe um de três modos; ele liga sozinho quando um jogo da aba Meus jogos abre e desfaz tudo quando fecha.</summary>
public sealed class GameBoostPage : ToolPageBase
{
    private static readonly (string Text, string[] Lines)[] Cards =
    {
        ("Bom para notebook.", new[] { "Prioridade para o jogo", "Fecha só ajudantes de fundo", "Não muda a energia" }),
        ("Recomendado para a maioria.", new[] { "Energia máxima", "Prioridade alta para o jogo", "Libera memória RAM", "Pausa serviços que não fazem falta" }),
        ("Tudo pelo FPS.", new[] { "Tudo do Desempenho", "Pede para fechar as outras janelas", "Se algo não foi salvo, pergunta antes" }),
    };
    private readonly StackPanel _status = new();
    private readonly System.Windows.Controls.Primitives.UniformGrid _cards = new() { Columns = 3, Margin = new Thickness(0, 6, 0, 6) };
    private readonly Border _never;

    public GameBoostPage() : base("Modo Jogo", "Escolha uma vez. Ele liga sozinho quando um jogo abre e desfaz tudo quando fecha.")
    {
        Body.Children.Add(_status);
        Body.Children.Add(_cards);
        _never = NeverClose();
        _never.Visibility = Visibility.Collapsed;
        var row = new WrapPanel();
        var open = SmallButton("Programas que ele nunca fecha", (_, _) => _never.Visibility = _never.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible);
        open.Margin = new Thickness(0, 0, 14, 8);
        row.Children.Add(open);
        var hint = Muted("Antivírus, antitrapaça, lojas de jogos, Discord, Spotify e OBS já ficam de fora.");
        hint.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(hint);
        Body.Children.Add(row);
        Body.Children.Add(_never);
        Loaded += (_, _) => { AppServices.Boost.Changed -= OnChanged; AppServices.Boost.Changed += OnChanged; Render(); };
        Unloaded += (_, _) => AppServices.Boost.Changed -= OnChanged;
    }

    private void OnChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(Render));

    private void Render()
    {
        var boost = AppServices.Boost;
        var current = GameModePresets.Detect(boost.Settings);

        // no modo de agora
        _status.Children.Clear();
        var line = new DockPanel();
        var toggle = SmallButton(boost.IsActive ? "Desligar" : "Ligar agora", async (s, _) => await ToggleAsync((Button)s));
        toggle.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(toggle, Dock.Right);
        line.Children.Add(toggle);
        line.Children.Add(new Border
        {
            Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Margin = new Thickness(2, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = Brush(boost.IsActive || boost.Settings.BoostAuto ? "OkBrush" : "MutedBrush"),
        });
        string mode = current?.Name ?? "personalizado";
        var text = new StackPanel();
        bool game = boost.ActiveGame is { Length: > 0 } && boost.ActiveGame != "manual";
        text.Children.Add(new TextBlock
        {
            Text = boost.IsActive ? "Ligado: modo " + mode + (game ? $" ({boost.ActiveGame})" : "") : boost.Settings.BoostAuto ? "Pronto: modo " + mode : "Escolha um modo",
            FontSize = 16, FontWeight = FontWeights.SemiBold,
        });
        text.Children.Add(Muted(boost.IsActive ? Report(boost.LastReport)
            : boost.Settings.BoostAuto ? "Vigiando os jogos da aba Meus jogos." : "Depois é só abrir o jogo."));
        line.Children.Add(text);
        _status.Children.Add(CardOf(line));

        _cards.Children.Clear();
        foreach (var preset in GameModePresets.All)
        {
            bool on = current?.Index == preset.Index;
            var body = new DockPanel();
            var use = SmallButton(on ? "Escolhido" : "Usar este", (_, _) => Choose(preset), on);
            use.Margin = new Thickness(0, 16, 0, 0);
            use.HorizontalAlignment = HorizontalAlignment.Stretch;
            use.Padding = new Thickness(10, 9, 10, 9);
            DockPanel.SetDock(use, Dock.Bottom);
            body.Children.Add(use);
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = preset.Name, FontSize = 22, FontWeight = FontWeights.Bold });
            info.Children.Add(Muted(Cards[preset.Index].Text, 13));
            foreach (string item in Cards[preset.Index].Lines)
            {
                var t = new TextBlock { FontSize = 13.5, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
                t.Inlines.Add(new System.Windows.Documents.Run("✓   ") { Foreground = Brush("OkBrush"), FontWeight = FontWeights.Bold });
                t.Inlines.Add(new System.Windows.Documents.Run(item));
                info.Children.Add(t);
            }
            body.Children.Add(info);
            var card = CardOf(body);
            card.Padding = new Thickness(22, 18, 22, 18);
            card.Margin = new Thickness(0, 0, 10, 8);
            if (on)
            {
                card.BorderBrush = Brush("AccentBrush");
                card.BorderThickness = new Thickness(2);
                card.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xC4, 0x00));
            }
            _cards.Children.Add(card);
        }
    }

    private static string Report(BoostReport? r)
    {
        if (r is null) return "Tudo volta ao normal quando desligar.";
        var parts = new List<string>();
        if (r.PowerPlan is not null) parts.Add("energia máxima");
        if (r.PriorityRaised) parts.Add("prioridade no jogo");
        if (r.Closed.Count > 0) parts.Add(r.Closed.Count == 1 ? "1 programa fechado" : $"{r.Closed.Count} programas fechados");
        if (r.MemoryFreedBytes > 0) parts.Add($"{r.MemoryFreedBytes / 1024.0 / 1024:0} MB de RAM liberados");
        if (r.ServicesPaused is { Count: > 0 } s) parts.Add($"{s.Count} serviços pausados");
        return parts.Count == 0 ? "Tudo volta ao normal quando desligar." : "Agora: " + string.Join(", ", parts) + ".";
    }

    private void Choose(GameModePreset preset)
    {
        GameModePresets.Apply(AppServices.Settings, preset);
        AppServices.Boost.SetAuto(true);   // salva e já passa a vigiar os jogos
        SetStatus($"Modo {preset.Name} escolhido." + (AppServices.Boost.IsActive ? " Vale no próximo jogo." : ""), "OkBrush");
        Render();
    }

    private async Task ToggleAsync(Button button)
    {
        button.IsEnabled = false;
        if (AppServices.Boost.IsActive) await AppServices.Boost.DeactivateAsync();
        else await AppServices.Boost.ActivateNowAsync();
        if (AppServices.Boost.LastError is { } error) SetStatus("Não foi possível alterar o Modo Jogo: " + error, "BadBrush");
        Render();
    }

    private Border NeverClose()
    {
        var box = new TextBox { Text = string.Join(", ", AppServices.Settings.BoostNeverClose), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 6, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Programas que o Modo Jogo nunca fecha");
        var save = SmallButton("Salvar", (_, _) =>
        {
            var list = box.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n).Where(n => n.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
            AppServices.Settings.BoostNeverClose = list;
            AppServices.Settings.Save();
            box.Text = string.Join(", ", list);
            SetStatus("Lista salva.", "OkBrush");
        }, true);
        save.VerticalAlignment = VerticalAlignment.Bottom;
        var row = new DockPanel();
        DockPanel.SetDock(save, Dock.Right);
        row.Children.Add(save);
        var text = new StackPanel();
        text.Children.Add(Muted("Nomes separados por vírgula. Ex.: chrome, teams"));
        text.Children.Add(box);
        row.Children.Add(text);
        return CardOf(row);
    }
}
