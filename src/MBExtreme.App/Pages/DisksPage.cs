using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MBExtreme.Core.Progress;
using MBExtreme.Core.Sensors;
using MBExtreme.Core.Storage;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Meus discos: um cartão por disco com saúde, temperatura, velocidade ao vivo e o espaço de cada unidade, com Otimizar, Verificar
/// erros e Medir velocidade na própria unidade. Juntou as antigas abas "Visão geral" e "Saúde, desfragmentar e TRIM".
/// </summary>
public sealed class DisksPage : ToolPageBase
{
    private const double Gb = 1024.0 * 1024 * 1024;

    private sealed class DiskCard
    {
        public required Border View { get; init; }
        public required TextBlock Title { get; init; }
        public required TextBlock Health { get; init; }
        public required TextBlock Speed { get; init; }
        public required LiveChart Chart { get; init; }
        public required StackPanel Volumes { get; init; }
        public List<double> Read { get; } = new();
        public List<double> Write { get; } = new();
        public string Model { get; init; } = "";
        public string Key { get; init; } = "";
    }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<string, DiskCard> _cards = new();
    private readonly ContentControl _stats = new();
    private readonly StackPanel _cardHost = new() { Margin = new Thickness(0, 14, 0, 0) };
    private readonly StackPanel _bench = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly bool _actions;
    private IReadOnlyList<DriveEntry> _drives = Array.Empty<DriveEntry>();
    private IReadOnlyList<DiskInfo> _health = Array.Empty<DiskInfo>();
    private IReadOnlySet<char> _protected = new HashSet<char>();
    private bool _busy;
    private int _tick;

    /// <param name="actions">Otimizar, Verificar erros e Medir velocidade (plano Essencial); sem eles a tela só mostra.</param>
    public DisksPage(bool actions) : base("Meus discos", "Saúde, temperatura, espaço e velocidade de cada disco.")
    {
        _actions = actions;
        AddButton("Atualizar", async (_, _) => await ReloadAllAsync(), false);
        _stats.Content = Muted("Lendo a saúde dos discos...");   // a leitura do SMART pode levar alguns segundos
        Body.Children.Add(_stats);
        Body.Children.Add(_bench);
        Body.Children.Add(_cardHost);
        if (!actions) Body.Children.Add(Muted("Otimizar, verificar erros e medir a velocidade fazem parte do plano Essencial."));

        _timer.Tick += async (_, _) => await TickAsync();
        Loaded += async (_, _) =>
        {
            _timer.Start();
            await ReloadDrivesAsync();
            await TickAsync();
            await LoadHealthAsync();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    private async Task ReloadAllAsync()
    {
        await ReloadDrivesAsync(true);
        await LoadHealthAsync();
    }

    // ---------------------------------------------------------------- saúde (SMART) e números do topo

    private async Task LoadHealthAsync()
    {
        try
        {
            var data = await Task.Run(() =>
            {
                IReadOnlyList<DiskInfo> disks;
                try { disks = StorageService.WithSmart(StorageService.PhysicalDisks()); }
                catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException) { disks = Array.Empty<DiskInfo>(); }
                return (Disks: disks, Protected: DiskMaintenance.ProtectedDrives(), Optimize: DiskMaintenance.ScheduledOptimize(), Trim: DiskMaintenance.TrimEnabled());
            });
            _health = data.Disks;
            _protected = data.Protected;
            if (_health.Count > 0) await Task.Run(() => new DiskHistory().Record(_health, DateTimeOffset.Now));

            var grades = _health.Select(d => DiskHealth.Grade(d).Grade).ToList();
            var worst = grades.Count == 0 ? DiskGrade.Unknown : grades.Contains(DiskGrade.Bad) ? DiskGrade.Bad : grades.Contains(DiskGrade.Caution) ? DiskGrade.Caution
                : grades.All(g => g == DiskGrade.Unknown) ? DiskGrade.Unknown : DiskGrade.Good;
            var health = OptimizeKit.Stat("Saúde", DiskHealth.GradeText(worst), $"{_health.Count} disco(s)", DiskHealth.GradeBrush(worst));
            health.Value.Foreground = Brush(DiskHealth.GradeBrush(worst));
            var trim = OptimizeKit.Stat("TRIM dos SSDs", data.Trim switch { true => "Ligado", false => "Desligado", null => "—" },
                data.Trim == false ? "ligue na aba Ajustes" : "mantém o SSD rápido", data.Trim == false ? "BadBrush" : "MutedBrush");
            var auto = OptimizeKit.Stat("Otimização automática", data.Optimize is null ? "—" : data.Optimize.Enabled ? "Ligada" : "Desligada",
                data.Optimize?.LastRun is { } last ? $"última: {last.ToLocalTime():dd/MM HH:mm}" : "TRIM no SSD, desfragmenta só HD",
                data.Optimize?.Enabled == false ? "WarnBrush" : "MutedBrush");
            long free = _drives.Sum(v => v.FreeBytes), total = _drives.Sum(v => v.TotalBytes);
            var space = OptimizeKit.Stat("Espaço livre", $"{free / 1e9:0} GB", $"de {total / 1e9:0} GB");
            _stats.Content = OptimizeKit.StatRow(health.Card, trim.Card, auto.Card, space.Card);
            foreach (var card in _cards.Values) ShowHealth(card);
            RefreshVolumes();
        }
        catch (IOException ex)
        {
            _stats.Content = null;
            SetStatus("Não foi possível ler a saúde dos discos: " + ex.Message, "WarnBrush");
        }
    }

    private DiskInfo? HealthOf(string model)
    {
        string a = Normalize(model);
        if (a.Length == 0) return null;
        return _health.FirstOrDefault(d => Normalize(d.Name) == a)
               ?? (_health.Where(d => Normalize(d.Name) is { Length: > 0 } b && (b.Contains(a) || a.Contains(b))).ToList() is { Count: 1 } one ? one[0] : null);
    }

    private void ShowHealth(DiskCard card)
    {
        if (HealthOf(card.Model) is not { } d) { card.Health.Text = ""; return; }
        var (grade, reason) = DiskHealth.Grade(d);
        var parts = new List<string> { "● " + DiskHealth.GradeText(grade) };
        if (d.Temperature is { } t && t > 0) parts.Add($"{t:0} °C");
        if (d.WearPercent is { } w) parts.Add($"desgaste {w:0}%");
        card.Health.Text = string.Join(" · ", parts);
        card.Health.Foreground = Brush(DiskHealth.GradeBrush(grade));
        card.Health.ToolTip = $"{DiskHealth.Kind(d)} · {d.SizeBytes / 1e9:0} GB" + (d.PowerOnHours is { } h ? $" · {h:N0} h ligado" : "") + "\n" + reason;
    }

    // ---------------------------------------------------------------- unidades e velocidade ao vivo

    private async Task ReloadDrivesAsync(bool force = false)
    {
        try
        {
            _drives = await Task.Run(() => DriveMap.List(force));
        }
        catch (Exception ex) when (ex is InvalidOperationException or AggregateException or IOException)
        {
            SetStatus("Não foi possível ler as unidades: " + ex.Message, "WarnBrush");
        }

        RefreshVolumes();
    }

    /// <summary>Cada unidade vai para um único cartão: nome igual primeiro, e só depois nome parecido se houver um só candidato.</summary>
    private void RefreshVolumes()
    {
        var owner = new Dictionary<string, string>();
        foreach (var drive in _drives)
        {
            string a = Normalize(drive.Model);
            var exact = _cards.Values.FirstOrDefault(c => a.Length > 0 && Normalize(c.Model) == a);
            if (exact is not null) { owner[drive.Letter] = exact.Key; continue; }
            var similar = _cards.Values.Where(c => a.Length > 0 && Normalize(c.Model).Length > 0 && (Normalize(c.Model).Contains(a) || a.Contains(Normalize(c.Model)))).ToList();
            if (similar.Count == 1) owner[drive.Letter] = similar[0].Key;
        }

        foreach (var card in _cards.Values)
        {
            card.Volumes.Children.Clear();
            var mine = _drives.Where(d => owner.TryGetValue(d.Letter, out var key) && key == card.Key).ToList();
            if (mine.Count == 0) card.Volumes.Children.Add(Muted("Nenhuma letra de unidade encontrada neste disco."));
            foreach (var d in mine) card.Volumes.Children.Add(VolumeRow(d));
        }

        ShowOrphans(_drives.Where(d => !owner.ContainsKey(d.Letter)).ToList());
    }

    private async Task TickAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var monitor = await AppServices.Monitor;
            var groups = await Task.Run(monitor.ReadAll);
            bool created = false;
            var seen = new Dictionary<string, int>();
            foreach (var group in groups.Where(g => g.Type == "Storage"))
            {
                int n = seen.TryGetValue(group.Name, out var count) ? count : 0;
                seen[group.Name] = n + 1;
                created |= Update(group, $"{group.Name}#{n}");
            }

            if (created) RefreshVolumes();
            else if (++_tick % 30 == 0) await ReloadDrivesAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or AggregateException)
        {
            SetStatus("Não foi possível ler a velocidade dos discos: " + ex.Message, "WarnBrush");
        }
        finally
        {
            _busy = false;
        }
    }

    private bool Update(SensorGroup group, string key)
    {
        bool created = false;
        if (!_cards.TryGetValue(key, out var card))
        {
            card = Build(group.Name, key);
            _cards[key] = card;
            _cardHost.Children.Add(card.View);
            ShowHealth(card);
            created = true;
        }

        double? Value(string name) => group.Sensors.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
        double read = Value("Read Rate") ?? 0, write = Value("Write Rate") ?? 0;
        card.Read.Add(read / 1_048_576);
        card.Write.Add(write / 1_048_576);
        if (card.Read.Count > 60) { card.Read.RemoveAt(0); card.Write.RemoveAt(0); }
        card.Chart.Update(card.Read.ToList(), card.Write.ToList());

        var parts = new List<string> { $"Leitura {read / 1_048_576:0.0} MB/s", $"Gravação {write / 1_048_576:0.0} MB/s" };
        if (Value("Total Activity") is double activity) parts.Add($"Atividade {activity:0}%");
        card.Speed.Text = string.Join("  ·  ", parts);
        return created;
    }

    private DiskCard Build(string model, string key)
    {
        var title = new TextBlock { Text = model, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var health = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var top = new DockPanel();
        DockPanel.SetDock(health, Dock.Right);
        top.Children.Add(health);
        top.Children.Add(title);
        var speed = new TextBlock { FontSize = 12, Foreground = Brush("MutedBrush"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
        var chart = new LiveChart(60, Color.FromRgb(0xFF, 0xC4, 0x00), Color.FromRgb(0xE8, 0xE8, 0xEC))
        {
            Height = 56,
            Margin = new Thickness(0, 8, 0, 4),
            FormatMax = v => $"{v:0} MB/s",
            ToolTip = "Leitura em amarelo, gravação em branco",
        };
        var volumes = new StackPanel();

        var stack = new StackPanel();
        stack.Children.Add(top);
        stack.Children.Add(speed);
        stack.Children.Add(chart);
        stack.Children.Add(volumes);
        var view = CardOf(stack);
        view.Margin = new Thickness(0, 0, 0, 12);
        return new DiskCard { View = view, Title = title, Health = health, Speed = speed, Chart = chart, Volumes = volumes, Model = model, Key = key };
    }

    private static string Normalize(string text) => new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private Border? _orphanCard;

    private void ShowOrphans(IReadOnlyList<DriveEntry> orphans)
    {
        if (_orphanCard is not null) _cardHost.Children.Remove(_orphanCard);
        _orphanCard = null;
        if (orphans.Count == 0) return;

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "Outras unidades", FontSize = 15, FontWeight = FontWeights.SemiBold });
        foreach (var d in orphans) stack.Children.Add(VolumeRow(d));
        _orphanCard = CardOf(stack);
        _cardHost.Children.Add(_orphanCard);
    }

    /// <summary>Unidade: barra de espaço (verde livre, laranja ou vermelho usado) e as ações à direita.</summary>
    private UIElement VolumeRow(DriveEntry d)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        string name = string.IsNullOrWhiteSpace(d.Label) ? d.Name : $"{d.Name} {d.Label}";
        string kind = d.Media is { Length: > 0 } m ? $" · {m}" : "";
        bool restore = d.Letter.Length > 0 && _protected.Contains(char.ToUpperInvariant(d.Letter[0]));
        var head = new DockPanel();
        if (_actions)
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            string drive = d.Name;
            actions.Children.Add(Mini("Verificar erros", async () => await CheckAsync(drive), "Procura erros no sistema de arquivos sem desligar o PC (chkdsk /scan)"));
            actions.Children.Add(Mini("Medir velocidade", async () => await BenchAsync(drive), "Mede leitura e gravação com a ferramenta do Windows"));
            actions.Children.Add(Mini("Otimizar", async () => await OptimizeAsync(drive), "TRIM no SSD, desfragmentação no HD (o Windows escolhe)", primary: true));
            DockPanel.SetDock(actions, Dock.Right);
            head.Children.Add(actions);
        }
        head.Children.Add(new TextBlock { Text = $"{name} · {d.Format}{kind}", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(head);
        panel.Children.Add(UsageBar.Create(d.UsedPercent));
        panel.Children.Add(new TextBlock
        {
            Text = $"{d.FreeBytes / Gb:0.#} GB livres de {d.TotalBytes / Gb:0.#} GB · {d.UsedPercent:0}% usado" + (restore ? " · ponto de restauração ligado" : ""),
            FontSize = 12,
            Foreground = Brush(d.UsedPercent >= 90 ? "BadBrush" : "MutedBrush"),
            Margin = new Thickness(0, 4, 0, 0),
        });
        return panel;
    }

    private Button Mini(string text, Func<Task> click, string tip, bool primary = false)
    {
        var b = new Button
        {
            Content = text, Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton"), Padding = new Thickness(10, 2, 10, 3), FontSize = 11.5,
            Margin = new Thickness(6, 0, 0, 0), ToolTip = tip,
        };
        b.Click += async (_, _) => await click();
        return b;
    }

    // ---------------------------------------------------------------- ações (vieram da antiga aba "Saúde, desfragmentar e TRIM")

    /// <summary>Verificação de erros sem desligar o PC (chkdsk /scan): o Windows lê o sistema de arquivos e só avisa.</summary>
    private async Task CheckAsync(string drive)
    {
        if (!StorageService.IsValidDrive(drive)) return;
        ShowProgress("Verificando erros em " + drive, "Verificação");
        IProgress<ProgressEvent> progress = new Progress<ProgressEvent>(Progress.Report);
        progress.Report(new ProgressEvent("Verificação", 10, "O Windows está lendo o sistema de arquivos (alguns minutos)"));
        var (ok, tail) = await Task.Run(() => StorageService.ScanErrors(drive));
        progress.Report(new ProgressEvent("Verificação", 100, "Concluído"));
        Progress.Finish(ok ? "Nenhum erro encontrado" : "O Windows encontrou algo para corrigir", ok,
            ok ? "O sistema de arquivos está em ordem." : "Abra Reparo do Windows › CHKDSK para corrigir no próximo reinício.\n" + tail);
    }

    /// <summary>Teste de velocidade com o WinSAT: leitura e gravação sequencial e aleatória 4K.</summary>
    private async Task BenchAsync(string drive)
    {
        if (!StorageService.IsValidDrive(drive)) return;
        var tests = DiskBench.Tests(drive[0]);
        _bench.Children.Clear();
        _bench.Children.Add(Heading($"Velocidade de {drive.TrimEnd('\\')}"));
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = tests.Count, Margin = new Thickness(0, 0, -10, 0) };
        var cells = tests.Select(t => OptimizeKit.Stat(t.Title, "…", "medindo", "MutedBrush")).ToList();
        foreach (var c in cells) grid.Children.Add(c.Card);
        _bench.Children.Add(grid);
        SetStatus("Medindo a velocidade (cerca de 1 minuto; evite usar o disco agora)...");
        for (int i = 0; i < tests.Count; i++)
        {
            var args = tests[i].Args;
            double? mbps = await Task.Run(() => DiskBench.Measure(args));
            cells[i].Value.Text = mbps is { } m ? $"{m:0} MB/s" : "—";
            cells[i].Detail.Text = mbps is null ? "o Windows não mediu" : "pelo WinSAT do Windows";
        }
        SetStatus("Velocidade medida. Em SSD NVMe a leitura sequencial passa de 2000 MB/s; em SSD SATA, perto de 500; em HD, 100 a 200.", "OkBrush");
    }

    private async Task OptimizeAsync(string drive)
    {
        ShowProgress("Otimizando " + drive, "Otimização");
        IProgress<ProgressEvent> progress = new Progress<ProgressEvent>(Progress.Report);
        progress.Report(new ProgressEvent("Otimização", 10, "O Windows está otimizando a unidade (pode demorar em HD)"));
        try
        {
            var (ok, message) = await Task.Run(() => StorageService.Optimize(drive));
            progress.Report(new ProgressEvent("Otimização", 100, "Concluído"));
            Progress.Finish(ok ? "Unidade otimizada" : "Não foi possível otimizar", ok, message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Progress.Finish("Não foi possível otimizar", false, ex.Message);
        }
    }

    protected override async void OnProgressClosed() => await ReloadAllAsync();
}
