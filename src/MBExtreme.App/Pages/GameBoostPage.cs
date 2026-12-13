using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Games;

namespace MBExtreme.UI.Pages;

/// <summary>Modo Jogo do MB Extreme: prepara o PC quando um jogo abre e devolve tudo quando ele fecha.</summary>
public sealed class GameBoostPage : ToolPageBase
{
    private readonly StackPanel _status = new();
    private readonly StackPanel _games = new();
    private readonly StackPanel _apps = new();
    private readonly StackPanel _running = new();
    private readonly Button _toggle;
    private readonly WrapPanel _presets = new();
    private readonly CheckBox _planBox, _memoryBox, _smartBox, _windowsBox, _servicesBox;

    public GameBoostPage() : base("Modo Jogo",
        "Quando um jogo da sua lista abre, o MB Extreme troca para o plano de energia de alto desempenho, pede para fechar os programas pesados que você escolher (sem forçar), tira o jogo do modo de eficiência do Windows, sobe a prioridade dele e, se quiser, libera RAM. Ao fechar o jogo, o plano de energia volta ao que era.")
    {
        _toggle = AddButton("Ativar agora", async (_, _) => await ToggleAsync());
        AddButton("Atualizar listas", (_, _) => Build(), false);

        Body.Children.Add(_status);
        Body.Children.Add(Heading("Modo"));
        Body.Children.Add(Muted("Escolha um modo. Ele liga quando um jogo da biblioteca abre e se desfaz quando o jogo fecha. As opções abaixo mostram o que cada um faz.", 11.5));
        Body.Children.Add(_presets);
        Body.Children.Add(Heading("Opções"));
        Body.Children.Add(OptionBox("Ativar sozinho quando um jogo da lista abrir", AppServices.Boost.Settings.BoostAuto, v => AppServices.Boost.SetAuto(v)));
        Body.Children.Add(_planBox = OptionBox("Trocar para o plano de energia de alto desempenho", AppServices.Boost.Settings.BoostSwitchPlan, v => Save(s => s.BoostSwitchPlan = v)));
        Body.Children.Add(_memoryBox = OptionBox("Liberar memória RAM ao ativar", AppServices.Boost.Settings.BoostCleanMemory, v => Save(s => s.BoostCleanMemory = v)));
        Body.Children.Add(_smartBox = OptionBox("Modo inteligente: fechar ajudantes de fundo (atualizadores, widgets, sincronização) e deixar os outros programas em segundo plano",
            AppServices.Boost.Settings.BoostSmart, v => Save(s => s.BoostSmart = v)));
        Body.Children.Add(_windowsBox = OptionBox("Modo Turbo: pedir para fechar também as outras janelas abertas (navegador, editores...). É como clicar no X: quem tiver algo sem salvar pergunta antes",
            AppServices.Boost.Settings.BoostCloseWindows, v => Save(s => s.BoostCloseWindows = v)));
        Body.Children.Add(_servicesBox = OptionBox("Pausar serviços do Windows que não fazem falta no jogo (pesquisa, downloads do Windows Update, telemetria, relatório de erros, SysMain, impressão...). Todos voltam quando o jogo fecha",
            AppServices.Boost.Settings.BoostPauseServices, v => Save(s => s.BoostPauseServices = v)));
        Body.Children.Add(Muted("Nunca são tocados: Windows, antivírus, antitrapaça, lojas de jogos (Steam, Epic, Battle.net...), Discord, Spotify, OBS, drivers e áudio. " +
            "Ao fechar o jogo, a prioridade volta, as tarefas do Windows religam e o OneDrive/Google Drive/Dropbox reabrem.", 11));
        var neverRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var neverSave = SmallButton("Salvar", (_, _) => { });
        DockPanel.SetDock(neverSave, Dock.Right);
        var neverBox = new TextBox { Text = string.Join(", ", AppServices.Boost.Settings.BoostNeverClose), Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(6, 3, 6, 3), ToolTip = "Nomes dos programas sem .exe, separados por vírgula (ex.: chrome, Telegram)" };
        neverSave.Click += (_, _) =>
        {
            var list = neverBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Save(s => s.BoostNeverClose = list);
            neverBox.Text = string.Join(", ", list);
            SetStatus(list.Count == 0 ? "Lista \"nunca mexer\" vazia." : $"O Modo Jogo nunca vai mexer em: {string.Join(", ", list)}.", "OkBrush");
        };
        neverRow.Children.Add(neverSave);
        neverRow.Children.Add(new TextBlock { Text = "Nunca mexer em:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), FontSize = 12 });
        neverRow.Children.Add(neverBox);
        Body.Children.Add(neverRow);

        Body.Children.Add(Heading("Seus jogos"));
        Body.Children.Add(_games);
        Body.Children.Add(Muted("Abra o jogo e clique no programa dele na lista abaixo para adicioná-lo."));
        Body.Children.Add(_running);

        Body.Children.Add(Heading("Programas para fechar ao jogar"));
        Body.Children.Add(Muted("O MB Extreme pede para o programa fechar (como se você clicasse no X). Nada é encerrado à força, então você não perde dados."));
        Body.Children.Add(_apps);

        AppServices.Boost.Changed += (_, _) => Dispatcher.BeginInvoke(new Action(RenderStatus));
        Loaded += (_, _) => { BuildPresets(); Build(); };
    }

    private CheckBox OptionBox(string text, bool value, Action<bool> onChange)
    {
        var box = new CheckBox { Content = text, IsChecked = value, Foreground = Brush("TextBrush"), Margin = new Thickness(0, 3, 0, 3) };
        box.Click += (_, _) => { onChange(box.IsChecked == true); BuildPresets(); };
        return box;
    }

    /// <summary>Economia, Desempenho e Competitivo: cada um só marca as opções de baixo.</summary>
    private void BuildPresets()
    {
        _presets.Children.Clear();
        var settings = AppServices.Boost.Settings;
        var current = GameModePresets.Detect(settings);
        foreach (var preset in GameModePresets.All)
        {
            bool on = current?.Index == preset.Index;
            var panel = new StackPanel { Width = 210 };
            panel.Children.Add(new TextBlock { Text = (on ? "✓  " : "") + preset.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = on ? Brush("AccentBrush") : Brush("TextBrush") });
            panel.Children.Add(new TextBlock { Text = preset.Text, FontSize = 11.5, Foreground = Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            var b = new Button { Content = panel, Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(12, 10, 12, 10), HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top };
            if (on) { b.BorderBrush = Brush("AccentBrush"); b.BorderThickness = new Thickness(2); }
            b.Click += (_, _) =>
            {
                Save(s => GameModePresets.Apply(s, preset));
                _planBox.IsChecked = preset.SwitchPlan;
                _memoryBox.IsChecked = preset.CleanMemory;
                _smartBox.IsChecked = preset.Smart;
                _windowsBox.IsChecked = preset.CloseWindows;
                _servicesBox.IsChecked = preset.PauseServices;
                SetStatus($"Modo {preset.Name} escolhido.", "OkBrush");
                BuildPresets();
            };
            _presets.Children.Add(b);
        }
        if (current is null) _presets.Children.Add(Muted("Agora: personalizado.", 11));
    }

    private static void Save(Action<MBExtreme.Core.Settings.AppSettings> change)
    {
        change(AppServices.Boost.Settings);
        AppServices.Boost.Settings.Save();
    }

    private async Task ToggleAsync()
    {
        _toggle.IsEnabled = false;
        try
        {
            if (AppServices.Boost.IsActive) await AppServices.Boost.DeactivateAsync();
            else await AppServices.Boost.ActivateNowAsync();
        }
        finally
        {
            _toggle.IsEnabled = true;
        }

        if (AppServices.Boost.LastError is { } error) SetStatus("Não foi possível alterar o Modo Jogo: " + error, "BadBrush");
    }

    private void Build()
    {
        RenderStatus();
        var settings = AppServices.Boost.Settings;

        _games.Children.Clear();
        if (settings.GameProcesses.Count == 0) _games.Children.Add(Muted("Nenhum jogo na lista ainda."));
        foreach (string game in settings.GameProcesses.ToList())
        {
            string g = game;
            _games.Children.Add(Row(g + ".exe", "Ativa o Modo Jogo quando este programa abre.",
                SmallButton("Remover", (_, _) =>
                {
                    settings.GameProcesses.Remove(g);
                    settings.Save();
                    AppServices.Boost.RefreshGames();
                    Build();
                })));
        }

        _running.Children.Clear();
        var windows = new List<(string Name, string Title)>();
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        if (p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.MainWindowTitle) && p.Id != Environment.ProcessId)
                            windows.Add((p.ProcessName, p.MainWindowTitle));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                }
            }
        }
        catch (InvalidOperationException) { }

        foreach (var w in windows.DistinctBy(w => w.Name).OrderBy(w => w.Name).Take(25))
        {
            if (settings.GameProcesses.Contains(w.Name, StringComparer.OrdinalIgnoreCase)) continue;
            string name = w.Name;
            _running.Children.Add(Row(name + ".exe", w.Title,
                SmallButton("Adicionar como jogo", (_, _) =>
                {
                    settings.GameProcesses.Add(name);
                    settings.Save();
                    AppServices.Boost.RefreshGames();
                    Build();
                })));
        }

        _apps.Children.Clear();
        var candidates = GameBoostService.SuggestedCloseApps.Concat(settings.BoostCloseApps).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (string app in candidates)
        {
            string a = app;
            bool running = Process.GetProcessesByName(a).Length > 0;
            var box = new CheckBox
            {
                IsChecked = settings.BoostCloseApps.Contains(a, StringComparer.OrdinalIgnoreCase),
                Content = a + (running ? "  (aberto agora)" : ""),
                Foreground = Brush("TextBrush"),
                Margin = new Thickness(0, 3, 0, 3),
            };
            box.Click += (_, _) =>
            {
                if (box.IsChecked == true) { if (!settings.BoostCloseApps.Contains(a, StringComparer.OrdinalIgnoreCase)) settings.BoostCloseApps.Add(a); }
                else settings.BoostCloseApps.RemoveAll(x => x.Equals(a, StringComparison.OrdinalIgnoreCase));
                settings.Save();
            };
            _apps.Children.Add(box);
        }
    }

    private void RenderStatus()
    {
        var boost = AppServices.Boost;
        _toggle.Content = boost.IsActive ? "Desativar" : "Ativar agora";
        _status.Children.Clear();
        var text = new StackPanel();
        text.Children.Add(new TextBlock
        {
            Text = boost.IsActive ? "Modo Jogo ativo" + (boost.ActiveGame is { } g && g != "manual" ? $" ({g})" : "") : "Modo Jogo desligado",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(boost.IsActive ? "OkBrush" : "TextBrush"),
        });
        if (boost.IsActive && boost.LastReport is { } r)
        {
            text.Children.Add(Muted(
                (r.PowerPlan is { } p ? $"Plano de energia: {p}. " : "") +
                (r.Closed.Count > 0 ? $"Fechou: {string.Join(", ", r.Closed)}. " : "") +
                (r.PriorityRaised ? "Prioridade do jogo aumentada. " : "") +
                (r.MemoryFreedBytes > 0 ? $"RAM liberada: {r.MemoryFreedBytes / 1024.0 / 1024:0} MB. " : "") +
                (r.Lowered > 0 ? $"{r.Lowered} programa(s) em segundo plano. " : "") +
                (r.ServicesPaused is { Count: > 0 } sp ? $"Pausado: {string.Join(", ", sp)}." : "")));
        }
        else
        {
            text.Children.Add(Muted(boost.Settings.BoostAuto
                ? "Vigiando a lista de jogos. Ele liga sozinho quando um jogo abrir."
                : "Ligue \"Ativar sozinho\" e adicione seus jogos, ou use \"Ativar agora\"."));
        }

        _status.Children.Add(CardOf(text));
    }
}
