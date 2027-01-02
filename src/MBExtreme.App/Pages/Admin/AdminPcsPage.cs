using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Conta › Computadores: todo PC com o MB Extreme, com ou sem conta, em linhas finas. Quem pediu ajuda fica em cima, em amarelo.
/// "Criar grupo" junta computadores numa pasta (uma empresa, por exemplo). Conectar abre o acesso e já conta o tempo do atendimento.
/// </summary>
public sealed class AdminPcsPage : AdminPageBase
{
    private readonly ContentControl _kpis = new() { Focusable = false }, _list = new() { Focusable = false };
    private readonly Filters _filters;
    private readonly TextBox _search;
    private readonly Border _pickBar = new() { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), BorderBrush = Paint(Yellow), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBlock _pickCount = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
    private readonly TextBox _groupName;
    private readonly HashSet<string> _picked = new(), _closed = new();
    private readonly Button _create;
    private CentralPcs? _data;
    private bool _picking;

    public AdminPcsPage() : base("Computadores", "Todo PC com o MB Extreme, com ou sem conta. Atualiza sozinho.", 30)
    {
        _create = Action("Criar grupo", (_, _) => Pick(true), true);
        (var searchHost, _search) = Field("Buscar por PC, cliente, e-mail, grupo ou ID");
        _search.TextChanged += (_, _) => Render();
        _filters = new Filters("todos", Render, ("online", "Online"), ("ajuda", "Pediram ajuda"), ("atendimento", "Em atendimento"), ("todos", "Todos"));

        (var nameHost, _groupName) = Field("Nome do grupo, como: Empresa Xoenix");
        _groupName.MaxLength = 60;
        _groupName.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) await SaveAsync(); };
        var bar = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(_pickCount);
        buttons.Children.Add(Mini("Agrupar", async () => await SaveAsync(), true));
        buttons.Children.Add(Mini("Cancelar", () => Pick(false)));
        foreach (Button b in buttons.Children.OfType<Button>()) b.Padding = new Thickness(16, 7, 16, 7);
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        bar.Children.Add(nameHost);
        _pickBar.Child = bar;
        _pickBar.Background = Brush("SurfaceBrush");

        Body.Children.Add(_kpis);
        Body.Children.Add(Bar(searchHost, _filters));
        Body.Children.Add(_pickBar);
        Body.Children.Add(_list);
        Loaded += (_, _) => AdminSessions.Changed += OnSessions;
        Unloaded += (_, _) => AdminSessions.Changed -= OnSessions;
    }

    private async void OnSessions() => await ReloadAsync(quiet: true);

    protected override bool CanRefresh => !_picking;

    protected override async Task LoadAsync()
    {
        _data = await InviteApi.Central.CallAsync<CentralPcs>("computers");
        Render();
    }

    private string GroupOf(CentralPc p) => _data!.Groups.FirstOrDefault(g => g.Devices.Contains(p.DeviceId))?.Name ?? "";

    private void Render()
    {
        if (_data is not { } d) return;
        int online = d.Items.Count(p => p.Online), asking = d.Items.Count(p => p.Asking), busy = d.Items.Count(p => p.InSession);
        _kpis.Content = Kpis((online.ToString(), "online", false), (asking.ToString(), asking == 1 ? "pediu ajuda" : "pediram ajuda", asking > 0), (busy.ToString(), "em atendimento", false), (d.Items.Count.ToString(), "no total", false));
        _filters.Text("online", $"Online ({online})");
        _filters.Text("ajuda", $"Pediram ajuda ({asking})");
        _filters.Text("atendimento", $"Em atendimento ({busy})");
        _filters.Text("todos", $"Todos ({d.Items.Count})");

        var sections = CentralRules.Sections(d, _filters.Value, _search.Text);
        if (sections.Count == 0) { _list.Content = Empty(d.Items.Count == 0 ? "Nenhum computador ainda. Eles aparecem aqui quando o MB Extreme abre no PC do cliente." : "Nada encontrado com essa busca ou filtro."); return; }
        var table = new Table(("", 26), ("Computador", 3), ("Plano", 92), ("Cliente", 2.6), ("Peças", 3.2), ("ID", 96), ("Situação", 104), ("", 96), ("", 44));
        foreach (var s in sections)
        {
            if (s.Group is null) { table.Children.Add(Section(s.Title, s.Items.Count)); foreach (var p in s.Items) Line(table, p, 0); continue; }
            // buscando ou montando um grupo, as pastas ficam abertas
            bool open = _picking || _search.Text.Trim().Length > 0 || !_closed.Contains(s.Group.Id);
            table.Children.Add(Folder(s, open));
            if (!open) continue;
            if (s.Items.Count == 0) table.Children.Add(Empty("Pasta vazia. Use ⋯ num computador e escolha Colocar no grupo."));
            foreach (var p in s.Items) Line(table, p, 14);
        }
        _list.Content = table;
    }

    private Border Folder(PcSection s, bool open)
    {
        var g = s.Group!;
        bool asking = s.Items.Any(p => p.Asking);
        var row = new DockPanel();
        var more = More(() => new[]
        {
            Item("Mudar o nome", () => Rename(g)),
            Item("Mandar mensagem para o grupo", () => AdminMessagesPage.Open("grupo", g.Id, g.Name)),
            Item("Apagar a pasta", () => DeleteGroup(g)),
        });
        DockPanel.SetDock(more, Dock.Right);
        row.Children.Add(more);
        TextBlock Icon(string glyph, double size, Brush color) => new() { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, Foreground = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(Icon(open ? "\uE70D" : "\uE76C", 10, Brush("MutedBrush")));
        left.Children.Add(Icon("\uE8B7", 16, Paint(Yellow)));
        left.Children.Add(new TextBlock { Text = g.Name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        int online = s.Items.Count(p => p.Online);
        left.Children.Add(new TextBlock
        {
            Text = $"   {s.Items.Count} {(s.Items.Count == 1 ? "computador" : "computadores")} · {online} online" + (asking ? " · pediu ajuda" : ""), FontSize = 12.5,
            Foreground = asking ? Paint(Yellow) : Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center,
        });
        row.Children.Add(left);
        var b = new Border { Background = Brush("Surface2Brush"), BorderBrush = asking ? Paint(Yellow) : Brush("BorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 8, 0, 2), Cursor = System.Windows.Input.Cursors.Hand, Child = row };
        b.MouseLeftButtonUp += (_, e) =>
        {
            if (e.Handled || _picking) return;
            if (!_closed.Remove(g.Id)) _closed.Add(g.Id);
            Render();
        };
        return b;
    }

    private void Line(Table table, CentralPc p, double indent)
    {
        UIElement first;
        if (_picking)
        {
            var box = new CheckBox { IsChecked = _picked.Contains(p.DeviceId), VerticalAlignment = VerticalAlignment.Center, LayoutTransform = new ScaleTransform(0.85, 0.85), IsHitTestVisible = false };
            System.Windows.Automation.AutomationProperties.SetName(box, "Marcar " + p.PcName);
            first = box;
        }
        else first = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Fill = p.Asking ? Paint(Yellow) : p.InSession ? Paint(Red) : p.Online ? Paint(Green) : Brush("MutedBrush"), Opacity = p.Online ? 1 : 0.5 };

        string state = p.Asking ? "ajuda " + Ago(p.HelpAt!.Value, _data!.Now) : p.InSession ? "atendendo" : p.Online ? "online" : Ago(p.LastSeen, _data!.Now);
        var id = Cell(p.RustdeskId, "MutedBrush");
        id.FontFamily = new FontFamily("Consolas");
        var connect = Mini("Conectar", () => _ = ConnectAsync(p), p.Online);
        connect.IsEnabled = p.Online && p.RustdeskId.Length > 0 && !_picking;
        var more = More(() => Menu(p));
        more.IsEnabled = !_picking;
        string os = p.Os.Length > 0 ? "\n" + p.Os : "";
        var parts = Cell(CentralRules.Parts(p.Cpu, p.Gpu), "MutedBrush");
        parts.ToolTip = (p.Cpu + "\n" + p.Gpu + os).Trim();
        var name = Cell(p.PcName, bold: true);
        name.Margin = new Thickness(indent, 0, 10, 0);
        var who = Cell(!p.Account ? "Sem cadastro" : p.Name.Length > 0 ? p.Name : p.Email, p.Account ? "TextBrush" : "MutedBrush");
        if (p.Account) who.ToolTip = p.Email;
        table.Row(new UIElement?[]
        {
            first, name, PlanTag(CentralRules.PlanName(p.Plan, p.PlanStatus), p.Plan == "tecnico" && p.PlanStatus != "trialing"), who, parts, id,
            p.Asking ? Cell(state, Yellow) : p.InSession ? Cell(state, Red) : p.Online ? Cell(state, Green) : Cell(state, "MutedBrush"), connect, more,
        }, p.Asking, _picking ? () => { if (!_picked.Remove(p.DeviceId)) _picked.Add(p.DeviceId); Count(); Render(); } : null);
    }

    private IEnumerable<MenuItem?> Menu(CentralPc p)
    {
        string group = GroupOf(p);
        yield return p.Online && p.RustdeskId.Length > 0 ? Item("Enviar e pegar arquivos", () => _ = ConnectAsync(p, files: true)) : null;
        yield return p.RustdeskId.Length > 0 ? Item("Copiar o ID", () => { if (TryCopy(p.RustdeskId)) SetStatus("ID copiado.", "OkBrush"); }) : null;
        yield return Item("Mandar mensagem", () => AdminMessagesPage.Open("pc", p.DeviceId, p.PcName));
        yield return p.Account ? Item("Ver o cliente", () => AdminCustomersPage.Open(p.Uid)) : null;
        var groups = _data!.Groups.Where(g => g.Name != group).OrderBy(g => g.Name, StringComparer.Create(Br, true)).Select(g => Item(g.Name, () => _ = Put(g, p))).ToList();
        groups.Add(Item("Novo grupo...", () => { _picked.Clear(); _picked.Add(p.DeviceId); Pick(true); }));
        yield return Item("Colocar no grupo", null, groups.ToArray());
        yield return group.Length > 0 ? Item("Tirar do grupo", () => _ = TakeOut(p)) : null;
        yield return Item("Esquecer este computador", () => Forget(p));
    }

    private async Task ConnectAsync(CentralPc p, bool files = false)
    {
        var (text, brush) = await AdminSessions.ConnectAsync(p, GroupOf(p), files);
        SetStatus(text, brush);
    }

    // ------------------------------------------------------------ grupos

    private void Pick(bool on)
    {
        _picking = on;
        if (!on) { _picked.Clear(); _groupName.Text = ""; }
        _pickBar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _create.IsEnabled = !on;
        SetStatus(on ? "Dê um nome, marque os computadores e aperte Agrupar." : "");
        Count();
        Render();
        if (on) _groupName.Focus();
    }

    private void Count() => _pickCount.Text = _picked.Count == 1 ? "1 marcado" : $"{_picked.Count} marcados";

    private async Task SaveAsync()
    {
        string name = _groupName.Text.Trim();
        if (name.Length < 2) { SetStatus("Escreva o nome do grupo.", "WarnBrush"); _groupName.Focus(); return; }
        if (_picked.Count == 0) { SetStatus("Marque pelo menos um computador na lista.", "WarnBrush"); return; }
        try
        {
            await InviteApi.Central.DoAsync("saveGroup", new { name, devices = _picked.ToArray() });
            int n = _picked.Count;
            Pick(false);
            await ReloadAsync(quiet: true);
            SetStatus($"Grupo \"{name}\" criado com {n} {(n == 1 ? "computador" : "computadores")}.", "OkBrush");
        }
        catch (LicenseNetworkException ex) { SetStatus(ex.Message, "BadBrush"); }
    }

    private Task Put(CentralGroup g, CentralPc p) => DoAsync("saveGroup", new { id = g.Id, name = g.Name, devices = g.Devices.Append(p.DeviceId).Distinct().ToArray() }, $"{p.PcName} está no grupo \"{g.Name}\".");

    private Task TakeOut(CentralPc p)
    {
        var g = _data!.Groups.First(x => x.Devices.Contains(p.DeviceId));
        return DoAsync("saveGroup", new { id = g.Id, name = g.Name, devices = g.Devices.Where(d => d != p.DeviceId).ToArray() }, $"{p.PcName} saiu do grupo \"{g.Name}\".");
    }

    private async void Rename(CentralGroup g)
    {
        var dialog = new FormDialog(Window.GetWindow(this), "Mudar o nome do grupo", "Os computadores continuam na pasta.", "Guardar");
        var name = dialog.Text("Nome", g.Name, 60);
        dialog.Validator = () => name().Trim().Length < 2 ? "Escreva o nome do grupo." : null;
        dialog.ShowDialog();
        if (dialog.Confirmed) await DoAsync("saveGroup", new { id = g.Id, name = name().Trim(), devices = g.Devices.ToArray() }, "Nome do grupo mudado.");
    }

    private async void DeleteGroup(CentralGroup g)
    {
        var dialog = new FormDialog(Window.GetWindow(this), $"Apagar a pasta \"{g.Name}\"?", "Só a pasta some. Os computadores voltam para a lista.", "Apagar", danger: true);
        dialog.ShowDialog();
        if (dialog.Confirmed) await DoAsync("deleteGroup", new { id = g.Id }, "Pasta apagada.");
    }

    private async void Forget(CentralPc p)
    {
        var dialog = new FormDialog(Window.GetWindow(this), $"Esquecer {p.PcName}?", "Ele sai da lista. Se o MB Extreme abrir de novo nesse PC, com o suporte rápido ligado, ele volta.", "Esquecer", danger: true);
        dialog.ShowDialog();
        if (dialog.Confirmed) await DoAsync("forgetPc", new { deviceId = p.DeviceId }, $"{p.PcName} saiu da lista.");
    }
}
