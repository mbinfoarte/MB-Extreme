using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Diagnostics;
using MBExtreme.Core.Drivers;
using MBExtreme.Core.Hardware;
using MBExtreme.Core.Operations;
using MBExtreme.Core.Progress;
using MBExtreme.Core.Windows;
using MBExtreme.UI.Controls;
using Media = System.Windows.Media;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Drivers e BIOS no estilo do Painel: a roda com os tipos de peça, "Verificar" no centro (só lê), a lista por tipo com caixinhas
/// e "Instalar" um tipo de cada vez, com ponto de restauração antes. A BIOS só é informada: o MB não atualiza BIOS.
/// </summary>
public sealed class DriversPage : ToolPageBase
{
    private static readonly Media.Color YellowColor = Media.Color.FromRgb(0xFF, 0xC4, 0x00);
    private static readonly Media.Brush Yellow = new Media.SolidColorBrush(YellowColor);
    /// <summary>Tempo mínimo de cada item aceso na roda ao mostrar o resultado.</summary>
    private static readonly TimeSpan MinStep = TimeSpan.FromMilliseconds(350);
    private static (string Gpu, NvidiaLatest? Latest, DateTime At)? _latestCache;

    private readonly HealthWheelView _wheel = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _subtitle = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
    private readonly StackPanel _listHost = new() { Margin = new Thickness(0, 14, 0, 0) };
    private readonly StackPanel _moreHost = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Dictionary<string, CheckBox> _boxes = new();
    private readonly Dictionary<string, FrameworkElement> _groups = new();

    private DriverScanResult? _result;
    private IReadOnlyList<GpuDriverInfo> _gpus = Array.Empty<GpuDriverInfo>();
    /// <summary>Situação de cada item enquanto verifica ou instala (null: mostra o resultado).</summary>
    private readonly string?[] _live = new string?[DriverScan.Categories.Count];
    private readonly WheelState?[] _liveState = new WheelState?[DriverScan.Categories.Count];
    private int _working = -1;
    private bool _busy, _installing, _started;
    private CancellationTokenSource? _scanCts;

    public DriversPage() : base("Drivers e BIOS",
        "Verifica os drivers do PC e instala os que faltam ou estão velhos. Nada muda sem você mandar.")
    {
        _subtitle.Foreground = Brush("MutedBrush");
        var header = new StackPanel();
        header.Children.Add(_title);
        header.Children.Add(_subtitle);
        var root = new StackPanel();
        root.Children.Add(header);
        root.Children.Add(_wheel);
        Body.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(22, 18, 22, 8), BorderThickness = new Thickness(1),
            BorderBrush = Brush("BorderBrush"),
            Background = new Media.RadialGradientBrush(Media.Color.FromRgb(0x1A, 0x15, 0x05), Media.Color.FromRgb(0x0C, 0x0C, 0x0E)) { RadiusX = 0.6, RadiusY = 0.6 },
            Child = root,
        });
        Body.Children.Add(_listHost);

        var more = SmallButton("Mais opções", (_, _) =>
        {
            bool open = _moreHost.Visibility != Visibility.Visible;
            _moreHost.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (open && !_moreLoaded) _ = LoadMoreAsync();
        });
        more.HorizontalAlignment = HorizontalAlignment.Left;
        more.Margin = new Thickness(0, 16, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(more, "Mais opções: drivers instalados, remover drivers e BIOS");
        Body.Children.Add(more);
        Body.Children.Add(_moreHost);

        _wheel.ActionsFor = NodeActions;
        _wheel.NodeClicked += i =>
        {
            if (_busy || i < 0 || i >= DriverScan.Categories.Count) return;
            _wheel.Selected = i;
            var c = DriverScan.Categories[i];
            if (_result?.Categories.FirstOrDefault(s => s.Category.Id == c.Id) is { } s)
                _subtitle.Text = c.Title + ": " + Describe(s);
            if (_groups.TryGetValue(c.Id, out var group)) group.BringIntoView();
        };
        Loaded += (_, _) =>
        {
            if (_started) return;
            _started = true;
            ShowIdle();
        };
        Unloaded += (_, _) => _scanCts?.Cancel();
    }

    // ---------- roda ----------

    private void ShowIdle()
    {
        _wheel.Core.Running = false;
        _wheel.Core.Accent = YellowColor;
        _wheel.Core.Jump(100);
        _wheel.Number.Visibility = Visibility.Collapsed;
        _wheel.Caption.Text = "drivers e BIOS";
        _title.Text = "Seus drivers estão em dia?";
        _subtitle.Text = "Clique em Verificar no centro da roda. A verificação só lê: não instala nem muda nada.";
        RefreshNodes();
        SetCenter();
    }

    private void RefreshNodes()
    {
        var nodes = new List<WheelNode>(DriverScan.Categories.Count);
        for (int i = 0; i < DriverScan.Categories.Count; i++)
        {
            var c = DriverScan.Categories[i];
            var s = _result?.Categories.FirstOrDefault(x => x.Category.Id == c.Id);
            if (_live[i] is { } live)
                nodes.Add(new WheelNode(c.Title, live, _liveState[i] ?? WheelState.Pending, c.Glyph, c.Title));
            else if (s is null)
                nodes.Add(new WheelNode(c.Title, _busy ? "Aguardando" : "Não verificado", WheelState.Pending, c.Glyph, c.Title));
            else
                nodes.Add(new WheelNode(c.Title, s.Status, s.State, c.Glyph, c.Title + ": " + Describe(s)));
        }
        _wheel.SetNodes(nodes);
        _wheel.Active = _working;
    }

    private string Describe(CategorySummary s)
    {
        if (s.Category.Id == DriverScan.Bios)
            return _result?.Board is { } b
                ? $"{b.Brand} {b.Model}, BIOS {b.Bios}" + (b.BiosDate is { } d ? $" de {d:dd/MM/yyyy}" : "") + ". O MB não atualiza a BIOS: use Procurar mais nova."
                : "não deu para ler a placa-mãe.";
        if (s.Items.Count == 0) return s.Status.ToLowerInvariant() + ".";
        return string.Join("; ", s.Items.Take(3).Select(i => i.Device)) + (s.Items.Count > 3 ? $" (+{s.Items.Count - 3})" : "") + ".";
    }

    private int Selectable => _result is null ? 0 : _result.Items.Count(i => i.CanInstall && _boxes.TryGetValue(i.Key, out var b) && b.IsChecked == true);

    private void SetCenter()
    {
        if (_installing) { _wheel.CenterButton.Content = null; return; }
        if (_busy)
        {
            _wheel.CenterButton.Content = CenterButton("Parar", false, "Parar a verificação", "Para a verificação. Nada foi mudado no PC.", () => { _scanCts?.Cancel(); return Task.CompletedTask; });
            return;
        }
        int n = Selectable;
        _wheel.CenterButton.Content = n > 0
            ? CenterButton("Instalar", true, "Instalar os drivers marcados", "Instala os drivers marcados na lista, um tipo de cada vez, com ponto de restauração antes.", InstallSelectedAsync)
            : CenterButton(_result is null ? "Verificar" : "Verificar de novo", true, "Verificar os drivers", "Lê os drivers e procura versões novas, sem mudar nada.", ScanAsync);
    }

    private Button CenterButton(string label, bool primary, string name, string tip, Func<Task> click)
    {
        var b = new Button
        {
            Content = label, Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton"),
            Padding = new Thickness(18, 4, 18, 4), FontSize = 12.5, ToolTip = tip,
        };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += async (_, _) => await click();
        return b;
    }

    private Button Chip(string text, bool primary, string name, Func<Task> click)
    {
        var b = new Button
        {
            Content = text, Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton"),
            Padding = new Thickness(8, 1, 8, 2), FontSize = 11, Margin = new Thickness(0, 0, 6, 0),
        };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += async (_, _) => await click();
        return b;
    }

    /// <summary>Botões embaixo do nome de cada item da roda.</summary>
    private FrameworkElement? NodeActions(int i)
    {
        if (_busy || i < 0 || i >= DriverScan.Categories.Count) return null;
        var c = DriverScan.Categories[i];
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (c.Id == DriverScan.Bios)
        {
            if (_result is null) return null;
            row.Children.Add(Chip("Procurar mais nova", true, "Procurar BIOS mais nova no site do fabricante", () => { OpenBiosSite(); return Task.CompletedTask; }));
            row.Children.Add(Chip("Como atualizar", false, "Como atualizar a BIOS com segurança", () => { ShowBiosTips(); return Task.CompletedTask; }));
            return row;
        }
        if (_result?.Categories.FirstOrDefault(s => s.Category.Id == c.Id) is not { } sum) return null;
        var installable = sum.Items.Where(x => x.CanInstall).ToList();
        if (installable.Count > 0)
            row.Children.Add(Chip("Instalar", true, "Instalar: " + c.Title, () => InstallAsync(installable)));
        string? page = sum.Page ?? sum.Items.FirstOrDefault(x => !x.CanInstall && x.Page is not null)?.Page;
        if (page is not null)
            row.Children.Add(Chip("Página oficial", installable.Count == 0, "Página oficial: " + c.Title, () => { Open(page); return Task.CompletedTask; }));
        return row.Children.Count > 0 ? row : null;
    }

    private void SetProgress(double pct, string caption)
    {
        _wheel.Core.AnimateTo(pct);
        _wheel.Number.Text = $"{pct:0}%";
        _wheel.Caption.Text = caption;
    }

    private void BeginWork(bool installing)
    {
        _busy = true;
        _installing = installing;
        _wheel.Selected = -1;
        _wheel.Core.Running = true;
        _wheel.Core.Accent = YellowColor;
        _wheel.Core.Jump(0);
        _wheel.Number.Foreground = Yellow;
        _wheel.Number.Visibility = Visibility.Visible;
        Array.Clear(_live);
        Array.Clear(_liveState);
        RefreshNodes();
        SetCenter();
        _wheel.RefreshActions();
    }

    private void EndWork()
    {
        _busy = false;
        _installing = false;
        _working = -1;
        Array.Clear(_live);
        Array.Clear(_liveState);
        _wheel.Core.Running = false;
    }

    // ---------- verificar ----------

    private async Task ScanAsync()
    {
        if (_busy) return;
        _scanCts?.Cancel();
        var cts = _scanCts = new CancellationTokenSource();
        var token = cts.Token;
        BeginWork(false);
        _title.Text = "Verificando os drivers...";
        _subtitle.Text = "Só leitura: nada é instalado nem mudado agora.";
        _listHost.Children.Clear();
        _boxes.Clear();
        _groups.Clear();
        var notes = new List<string>();
        try
        {
            SetProgress(5, "lendo o PC");
            var (installed, problems, board, gpus) = await Task.Run(() =>
            {
                var a = Safe(DeviceDrivers.All, notes, "os drivers instalados") ?? Array.Empty<InstalledDriver>();
                var p = Safe(DeviceDrivers.Problems, notes, "os aparelhos com problema") ?? Array.Empty<ProblemDevice>();
                var b = Safe(DeviceDrivers.Board, notes, "a placa-mãe");
                var g = Safe(DriverService.GpuDrivers, notes, "a placa de vídeo") ?? Array.Empty<GpuDriverInfo>();
                return (a, p, b, g);
            });
            _gpus = gpus;
            token.ThrowIfCancellationRequested();

            SetProgress(20, "Windows Update");
            _subtitle.Text = "Procurando drivers novos no Windows Update. Pode levar alguns minutos.";
            var wuTask = Task.Run(() => Safe(DriverService.SearchWindowsUpdateDrivers, notes, "o Windows Update"));
            var nvTask = LatestNvidiaAsync(gpus, token);
            var pending = await wuTask;
            token.ThrowIfCancellationRequested();
            SetProgress(55, "NVIDIA");
            var nvidia = await nvTask;
            token.ThrowIfCancellationRequested();

            var result = DriverScan.Build(installed, problems, pending, gpus, nvidia, board, DateTime.Now);

            // mostra o resultado item por item na roda
            for (int i = 0; i < DriverScan.Categories.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                _working = i;
                _live[i] = "Verificando...";
                RefreshNodes();
                SetProgress(60 + 40.0 * i / DriverScan.Categories.Count, DriverScan.Categories[i].Title.ToLowerInvariant());
                await Task.Delay(MinStep, token);
                _live[i] = null;
                _result = new DriverScanResult(result.Categories.Take(i + 1).ToList(), result.Items, result.Board, result.UpdatesChecked);
            }
            _result = result;
            EndWork();
            ShowResult(notes);
        }
        catch (OperationCanceledException)
        {
            EndWork();
            _result = null;
            ShowIdle();
            _subtitle.Text = "Verificação parada. Nada foi mudado no PC.";
        }
    }

    private static T? Safe<T>(Func<T> read, List<string> notes, string what) where T : class?
    {
        try { return read(); }
        catch (Exception ex) when (ex is System.Management.ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException
                                   or InvalidOperationException or Win32Exception or IOException)
        {
            lock (notes) notes.Add($"Não deu para ler {what}.");
            return null;
        }
    }

    private static async Task<NvidiaLatest?> LatestNvidiaAsync(IReadOnlyList<GpuDriverInfo> gpus, CancellationToken token)
    {
        var nv = gpus.FirstOrDefault(g => g.Vendor == GpuVendor.Nvidia);
        if (nv is null) return null;
        if (_latestCache is { } c && c.Gpu == nv.Name && DateTime.Now - c.At < TimeSpan.FromHours(1)) return c.Latest;
        try
        {
            var latest = await NvidiaDriverUpdater.FindLatestAsync(nv.Name, token);
            _latestCache = (nv.Name, latest, DateTime.Now);
            return latest;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException || (ex is TaskCanceledException && !token.IsCancellationRequested))
        {
            return null;
        }
    }

    private void ShowResult(IReadOnlyList<string> notes)
    {
        var r = _result!;
        int n = r.Installable;
        var color = r.Items.Any(i => i.Kind == DriverItemKind.Missing) ? Brush("BadBrush") : n > 0 ? Yellow : Brush("OkBrush");
        _wheel.Core.Accent = color is Media.SolidColorBrush sb ? sb.Color : YellowColor;
        _wheel.Core.Jump(100);
        _wheel.Number.Foreground = color;
        _wheel.Number.Text = n > 0 ? n.ToString() : "OK";
        _wheel.Caption.Text = n == 1 ? "atualização" : n > 1 ? "atualizações" : "drivers em dia";
        System.Windows.Automation.AutomationProperties.SetName(_wheel.Core, n > 0 ? $"{n} drivers para instalar" : "Drivers em dia");
        _title.Text = n > 0 ? (n == 1 ? "1 driver para instalar" : $"{n} drivers para instalar") : r.Items.Count > 0 ? "Precisa do site do fabricante" : "Tudo em dia";
        _subtitle.Text = DriverScan.Summary(r) + (notes.Count > 0 ? " " + string.Join(" ", notes) : "") +
            (n > 0 ? " Confira a lista e clique em Instalar no centro." : "");
        RefreshNodes();
        BuildList();
        SetCenter();
        _wheel.RefreshActions();
    }

    // ---------- lista ----------

    private void BuildList()
    {
        _listHost.Children.Clear();
        _boxes.Clear();
        _groups.Clear();
        if (_result is not { } r || r.Items.Count == 0) return;

        foreach (var s in r.Categories.Where(s => s.Items.Count > 0))
        {
            var group = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var head = Heading($"{s.Category.Title} · {s.Status}");
            head.Margin = new Thickness(0, 6, 0, 4);
            group.Children.Add(head);
            var rows = new StackPanel();
            foreach (var item in s.Items) rows.Children.Add(ItemRow(item));
            group.Children.Add(CardOf(rows));
            _groups[s.Category.Id] = group;
            _listHost.Children.Add(group);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        buttons.Children.Add(SmallButton("Instalar selecionados", async (_, _) => await InstallSelectedAsync(), true));
        buttons.Children.Add(SmallButton("Marcar todos", (_, _) => SetAll(true)));
        buttons.Children.Add(SmallButton("Desmarcar todos", (_, _) => SetAll(false)));
        _listHost.Children.Add(buttons);
        _listHost.Children.Add(Muted("Antes de instalar, o MB cria um ponto de restauração. Para voltar, use a Central Desfazer. A NVIDIA vem do servidor oficial dela; " +
            "AMD e Intel vêm do Windows Update (para a versão mais nova, use a Página oficial).", 11.5));
    }

    private void SetAll(bool on)
    {
        foreach (var b in _boxes.Values.Where(b => b.IsEnabled)) b.IsChecked = on;
    }

    private UIElement ItemRow(DriverItem item)
    {
        var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var box = new CheckBox { IsChecked = item.CanInstall, IsEnabled = item.CanInstall, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, "Instalar: " + item.Device);
        box.Click += (_, _) => SetCenter();
        if (item.CanInstall) _boxes[item.Key] = box;
        g.Children.Add(box);

        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        name.Children.Add(new TextBlock { Text = item.Device, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = item.Device });
        string kind = item.Kind == DriverItemKind.Missing ? item.Current : "Atualização";
        string source = item.Source switch { DriverSource.Nvidia => "NVIDIA", DriverSource.WindowsUpdate => "Windows Update", _ => "Sem driver automático" };
        var detail = Muted($"{kind} · {source}", 11.5);
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        detail.ToolTip = item.Tip.Length > 0 ? item.Tip : null;
        name.Children.Add(detail);
        Grid.SetColumn(name, 1);
        g.Children.Add(name);

        string versions = item.New.Length == 0 ? "Procure no site do fabricante"
            : item.Current.Length > 0 && item.Kind == DriverItemKind.Update ? $"{item.Current} → {item.New}" : "Nova: " + item.New;
        var v = new TextBlock { Text = versions, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = versions,
            Foreground = item.CanInstall ? Brush("TextBrush") : Brush("WarnBrush"), Margin = new Thickness(0, 0, 8, 0) };
        Grid.SetColumn(v, 2);
        g.Children.Add(v);

        var date = new TextBlock { Text = FormatDate(item.Date), FontSize = 12, Foreground = Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(date, 3);
        g.Children.Add(date);

        if (item.Page is { } page)
        {
            var b = SmallButton("Página oficial", (_, _) => Open(page));
            b.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(b, "Página oficial: " + item.Device);
            Grid.SetColumn(b, 4);
            g.Children.Add(b);
        }
        return new Border { Child = g, BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Brush("Surface2Brush"), Padding = new Thickness(0, 2, 0, 2) };
    }

    /// <summary>"2026-11-01", "11/1/2026 12:00:00 AM" ou vazio, em dd/MM/aaaa.</summary>
    private static string FormatDate(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "—";
        foreach (var culture in new[] { System.Globalization.CultureInfo.InvariantCulture, System.Globalization.CultureInfo.CurrentCulture })
            if (DateTime.TryParse(text, culture, System.Globalization.DateTimeStyles.None, out var d)) return d.ToString("dd/MM/yyyy");
        return text.Length > 10 ? text[..10] : text;
    }

    // ---------- instalar ----------

    private Task InstallSelectedAsync()
    {
        if (_result is null) return Task.CompletedTask;
        var chosen = _result.Items.Where(i => i.CanInstall && _boxes.TryGetValue(i.Key, out var b) && b.IsChecked == true).ToList();
        if (chosen.Count == 0)
        {
            MessageBox.Show("Marque na lista os drivers que quer instalar.", "Drivers", MessageBoxButton.OK, MessageBoxImage.Information);
            return Task.CompletedTask;
        }
        return InstallAsync(chosen);
    }

    private async Task InstallAsync(IReadOnlyList<DriverItem> chosen)
    {
        if (_busy) return;
        var plan = DriverScan.InstallPlan(chosen);
        int total = plan.Sum(p => p.Items.Count);
        if (total == 0) return;
        var answer = MessageBox.Show(
            $"Instalar {total} driver(s)?\n\n" +
            "• Um ponto de restauração é criado antes.\n" +
            "• Um tipo de cada vez, na ordem da roda.\n" +
            "• A tela pode piscar. Salve o que estiver aberto.\n" +
            "• Pode ser preciso reiniciar o PC no final.",
            "Instalar drivers", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        BeginWork(true);
        _title.Text = "Instalando os drivers...";
        _subtitle.Text = "Criando o ponto de restauração.";
        SetProgress(2, "ponto de restauração");
        var restore = await Task.Run(() => RestorePointService.TryCreate("MB Extreme - antes dos drivers"));
        if (!restore.Ok)
        {
            var go = MessageBox.Show("Não deu para criar o ponto de restauração" + (restore.Error is { Length: > 0 } e ? $" ({e})" : "") +
                ".\n\nSem ele, não dá para voltar pela Restauração do Sistema. Instalar mesmo assim?",
                "Ponto de restauração", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (go != MessageBoxResult.Yes)
            {
                EndWork();
                ShowResult(Array.Empty<string>());
                _subtitle.Text = "Instalação cancelada. Nada foi mudado.";
                return;
            }
        }

        int done = 0, failed = 0;
        bool reboot = false;
        var messages = new List<string>();
        for (int g = 0; g < plan.Count; g++)
        {
            var (category, items) = plan[g];
            int index = DriverScan.Categories.ToList().FindIndex(c => c.Id == category.Id);
            _working = index;
            _live[index] = "Instalando...";
            _liveState[index] = WheelState.Pending;
            RefreshNodes();
            SetProgress(5 + 90.0 * g / plan.Count, category.Title.ToLowerInvariant());
            _subtitle.Text = $"Instalando {category.Title} ({items.Count} driver(s)).";

            var (ok, rb, msg) = await InstallGroupAsync(items);
            reboot |= rb;
            if (ok) done += items.Count; else failed += items.Count;
            if (msg.Length > 0) messages.Add($"{category.Title}: {msg}");
            _live[index] = ok ? (rb ? "Instalado (reinicie)" : "Instalado") : "Não instalou";
            _liveState[index] = ok ? WheelState.Ok : WheelState.Bad;
            RefreshNodes();
        }
        _working = -1;
        SetProgress(100, "concluído");

        string summary = $"{done} driver(s) instalado(s)" + (failed > 0 ? $", {failed} não instalou(aram)" : "") + ".";
        var result = failed > 0 && done == 0 ? OperationResult.Fail(summary) : reboot ? OperationResult.Reboot(summary + " Reinicie o PC para terminar.") : OperationResult.Ok(summary);
        OperationJournal.Shared.Record(new OperationInfo("drivers.install", OperationKind.Driver, $"Drivers instalados em {DateTime.Now:dd/MM/yyyy}",
            OperationRisk.Medium, NeedsAdmin: true, TargetId: restore.Ok ? "MB Extreme - antes dos drivers" : null), result, DateTimeOffset.Now);

        MessageBox.Show(summary + (reboot ? "\n\nReinicie o PC para terminar a instalação." : "") +
            (messages.Count > 0 ? "\n\n" + string.Join("\n", messages.Take(6)) : "") +
            "\n\nPara voltar, use a Central Desfazer.",
            "Drivers", MessageBoxButton.OK, failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);

        EndWork();
        _result = null;
        await ScanAsync();   // confere de novo o que ficou
    }

    private async Task<(bool Ok, bool Reboot, string Message)> InstallGroupAsync(IReadOnlyList<DriverItem> items)
    {
        bool ok = true, reboot = false;
        var notes = new List<string>();
        var nvidia = items.FirstOrDefault(i => i.Source == DriverSource.Nvidia);
        if (nvidia is not null && _gpus.FirstOrDefault(g => g.Vendor == GpuVendor.Nvidia) is { } gpu)
        {
            var progress = new Progress<ProgressEvent>(e => _wheel.Caption.Text = e.Message.Length > 30 ? "NVIDIA" : e.Message.ToLowerInvariant());
            try
            {
                var r = await NvidiaDriverUpdater.UpdateAsync(gpu, progress, CancellationToken.None);
                ok &= r.Ok;
                reboot |= r.RebootRecommended;
                if (!r.Ok) notes.Add(r.Message);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or Win32Exception or OperationCanceledException)
            {
                ok = false;
                notes.Add(ex.Message);
            }
        }

        var ids = items.Where(i => i.Source == DriverSource.WindowsUpdate).SelectMany(i => i.UpdateIds).Distinct().ToList();
        if (ids.Count > 0)
        {
            try
            {
                var r = await Task.Run(() => DriverService.InstallWindowsUpdateDrivers(ids));
                ok &= r.Ok;
                reboot |= r.RebootRequired;
                if (!r.Ok) notes.Add(r.Message);
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or IOException or System.Runtime.InteropServices.COMException)
            {
                ok = false;
                notes.Add(ex.Message);
            }
        }
        return (ok, reboot, string.Join(" ", notes));
    }

    // ---------- BIOS ----------

    private void OpenBiosSite()
    {
        if (_result?.Board is { } b)
            Open(b.SupportUrl ?? "https://www.google.com/search?q=" + Uri.EscapeDataString($"{b.Manufacturer} {b.Model} BIOS download"));
    }

    private static void ShowBiosTips() =>
        MessageBox.Show("Como atualizar a BIOS com segurança:\n\n" + string.Join("\n\n", BiosGuide.UpdateChecklist().Select(t => "• " + t)),
            "BIOS", MessageBoxButton.OK, MessageBoxImage.Information);

    // ---------- mais opções ----------

    private bool _moreLoaded;
    private IReadOnlyList<InstalledDriver> _drivers = Array.Empty<InstalledDriver>();
    private bool _showAll;
    private readonly TextBox _driverSearch = new() { Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 4, 0, 6) };
    private readonly StackPanel _driverList = new();

    private async Task LoadMoreAsync()
    {
        _moreLoaded = true;
        _moreHost.Children.Clear();

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        tools.Children.Add(SmallButton("Remover drivers", (_, _) => MainWindow.Current?.Go("driver-removal")));
        tools.Children.Add(SmallButton("Backup para formatar", (_, _) => MainWindow.Current?.Go("formatbackup")));
        tools.Children.Add(SmallButton("Como atualizar a BIOS", (_, _) => ShowBiosTips()));
        _moreHost.Children.Add(tools);

        _moreHost.Children.Add(Heading("Drivers instalados"));
        _moreHost.Children.Add(Choice(new[] { "Instalados", "Tudo" }, 0, i => { _showAll = i == 1; FillDrivers(); }));
        System.Windows.Automation.AutomationProperties.SetName(_driverSearch, "Procurar driver por aparelho, fabricante ou versão");
        _driverSearch.TextChanged += (_, _) => FillDrivers();
        _moreHost.Children.Add(Free(_driverSearch));
        _moreHost.Children.Add(Free(_driverList));
        _driverList.Children.Add(Muted("Lendo os drivers..."));

        var notes = new List<string>();
        _drivers = await Task.Run(() => Safe(DeviceDrivers.All, notes, "os drivers instalados")) ?? Array.Empty<InstalledDriver>();
        FillDrivers();
        if (notes.Count > 0) _driverList.Children.Insert(0, Muted(notes[0]));
    }

    private void FillDrivers()
    {
        _driverList.Children.Clear();
        string q = _driverSearch.Text.Trim();
        var list = _drivers.Where(d => _showAll || !d.IsWindowsGeneric)
            .Where(d => q.Length == 0 || d.Device.Contains(q, StringComparison.CurrentCultureIgnoreCase) || d.Manufacturer.Contains(q, StringComparison.CurrentCultureIgnoreCase) || d.Version.Contains(q, StringComparison.OrdinalIgnoreCase))
            .ToList();
        int generic = _drivers.Count(d => d.IsWindowsGeneric);
        _driverList.Children.Add(Muted($"{list.Count} de {_drivers.Count} drivers" + (_showAll ? "" : $" ({generic} genéricos do Windows escondidos; veja em Tudo)"), 11.5));
        var table = new CompactTable(new[]
        {
            new TableColumn("Aparelho"), new TableColumn("Tipo", 150), new TableColumn("Fabricante", 170),
            new TableColumn("Versão", 130), new TableColumn("Data", 90), new TableColumn("Assinatura", 100),
        }, checks: false);
        table.SetRows(list.OrderBy(d => DriverKinds.Of(d.Class + " " + d.Device).Title).ThenBy(d => d.Device, StringComparer.CurrentCultureIgnoreCase).Take(400).Select(d =>
        {
            var kind = DriverKinds.Of(d.Class + " " + d.Device);
            return new TableRow(null, CompactTable.Glyph(kind.Glyph), new object[]
            {
                d.Device, kind.Title, d.Manufacturer, d.Version, d.Date is { } date ? date.ToString("dd/MM/yyyy") : "—",
                CompactTable.Badge(d.Signed ? "Assinado" : "Sem assinatura", d.Signed ? "OkBrush" : "WarnBrush"),
            }, ToolTip: d.Inf);
        }).ToList());
        _driverList.Children.Add(table);
    }
}
