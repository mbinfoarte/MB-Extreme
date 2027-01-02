using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>
/// Molde das telas do administrador (área Conta): título com botões à direita, números no alto, filtros, tabela de linhas finas e a
/// atualização sozinha. Os dados vêm do servidor, que confere a conta em cada chamada.
/// </summary>
public abstract class AdminPageBase : ToolPageBase
{
    protected static readonly Color Yellow = Color.FromRgb(0xFF, 0xC4, 0x00), Green = Color.FromRgb(0x3D, 0xDC, 0x97), Red = Color.FromRgb(0xFF, 0x6B, 0x6B);
    private protected static Brush Paint(Color c, byte alpha = 0xFF) => new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));

    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer? _timer;
    private bool _loaded;

    /// <param name="refreshSeconds">Atualiza sozinha enquanto está na tela (0 = só ao abrir).</param>
    protected AdminPageBase(string title, string description, int refreshSeconds = 0) : base(title, description)
    {
        HideHeader();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(_actions, Dock.Right);
        head.Children.Add(_actions);
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        text.Children.Add(Muted(description, 12.5));
        head.Children.Add(text);
        Body.Margin = new Thickness(0);
        Body.Children.Add(head);
        if (refreshSeconds > 0)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(refreshSeconds) };
            _timer.Tick += async (_, _) => await ReloadAsync(quiet: true);
        }
        Loaded += async (_, _) => { _timer?.Start(); await ReloadAsync(quiet: _loaded); };
        Unloaded += (_, _) => _timer?.Stop();
    }

    /// <summary>Busca os dados e desenha. Erro de rede vira mensagem na tela.</summary>
    protected abstract Task LoadAsync();

    /// <summary>Falso enquanto a pessoa está escolhendo ou escrevendo: a tela não se redesenha embaixo dela.</summary>
    protected virtual bool CanRefresh => true;

    protected Task ReloadAsync(bool quiet = false) => RunOnce(async () =>
    {
        if (quiet && !CanRefresh) return;
        if (!InviteApi.Ready && !App.TourMode) { SetStatus("Entre com a sua conta de administrador.", "WarnBrush"); return; }
        if (!quiet) SetStatus("Carregando...");
        try
        {
            await LoadAsync();
            _loaded = true;
            if (!quiet) SetStatus("");
        }
        catch (LicenseNetworkException ex) { SetStatus("Não foi possível atualizar: " + ex.Message, "WarnBrush"); }
    });

    /// <summary>Faz uma ação no servidor, com o botão parado enquanto isso. Devolve se deu certo.</summary>
    private protected async Task<bool> DoAsync(string action, object data, string done, Button? button = null)
    {
        if (button is not null) button.IsEnabled = false;
        try
        {
            await InviteApi.Central.DoAsync(action, data);
            await ReloadAsync(quiet: true);
            SetStatus(done, "OkBrush");
            return true;
        }
        catch (LicenseNetworkException ex) { SetStatus(ex.Message, "BadBrush"); return false; }
        finally { if (button is not null) button.IsEnabled = true; }
    }

    protected Button Action(string text, RoutedEventHandler click, bool primary = false)
    {
        var b = SmallButton(text, click, primary);
        b.Padding = new Thickness(16, 8, 16, 8);
        b.FontSize = 13;
        b.Margin = new Thickness(8, 0, 0, 0);
        _actions.Children.Add(b);
        return b;
    }

    // ------------------------------------------------------------ peças

    /// <summary>Números no alto da tela. Brush vazio = cor normal do texto.</summary>
    private protected UIElement Kpis(params (string Value, string Label, bool Hot)[] items)
    {
        var grid = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -10, 12) };
        foreach (var (value, label, hot) in items)
        {
            var line = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            line.Inlines.Add(new System.Windows.Documents.Run(value) { FontSize = 20, FontWeight = FontWeights.Bold, Foreground = hot ? Paint(Yellow) : Brush("TextBrush") });
            line.Inlines.Add(new System.Windows.Documents.Run("  " + label) { FontSize = 12.5, Foreground = Brush("MutedBrush") });
            grid.Children.Add(new Border
            {
                Background = Brush("SurfaceBrush"), BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 7, 14, 9), Margin = new Thickness(0, 0, 10, 0), Child = line,
            });
        }
        return grid;
    }

    /// <summary>Campo com a dica escrita dentro (some ao digitar).</summary>
    private protected static (Grid Host, TextBox Box) Field(string hint, double size = 13)
    {
        var box = new TextBox { FontSize = size, Padding = new Thickness(12, 7, 12, 7), VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, hint);
        var label = new TextBlock
        {
            Text = hint, FontSize = size, Margin = new Thickness(15, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis,
        };
        box.TextChanged += (_, _) => label.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var host = new Grid();
        host.Children.Add(box);
        host.Children.Add(label);
        return (host, box);
    }

    private protected Button Mini(string text, Action click, bool primary = false)
    {
        var b = new Button { Content = text, Style = (Style)FindResource(primary ? "PrimaryButton" : "GhostButton"), Padding = new Thickness(11, 2, 11, 3), FontSize = 12, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Botão "⋯" com o menu da linha. Itens null não aparecem.</summary>
    private protected Button More(Func<IEnumerable<MenuItem?>> items)
    {
        var b = Mini("\u22EF", () => { });
        b.Margin = new Thickness(0);
        b.ToolTip = "Mais opções";
        System.Windows.Automation.AutomationProperties.SetName(b, "Mais opções");
        b.Click += (_, _) => OpenMenu(b, items());
        return b;
    }

    private protected void OpenMenu(UIElement at, IEnumerable<MenuItem?> items)
    {
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), PlacementTarget = at, Placement = PlacementMode.Bottom };
        foreach (var i in items)
            if (i is not null) menu.Items.Add(i);
        menu.IsOpen = true;
    }

    private protected MenuItem Item(string text, Action? click, params MenuItem[] children)
    {
        var m = new MenuItem { Header = text, Style = (Style)FindResource("DarkMenuItem") };
        if (click is not null) m.Click += (_, e) => { e.Handled = true; click(); };
        foreach (var c in children) m.Items.Add(c);
        return m;
    }

    private protected static Border PlanTag(string text, bool strong) => new()
    {
        CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
        Background = strong ? Paint(Yellow) : Paint(Green, 0x30),
        Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = strong ? Brushes.Black : Paint(Green), TextTrimming = TextTrimming.CharacterEllipsis },
    };

    private protected TextBlock Cell(string text, string brush = "TextBrush", bool bold = false) => new()
    {
        Text = text, FontSize = 12.5, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Brush(brush), VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0), ToolTip = text.Length > 18 ? text : null,
    };

    private protected static TextBlock Cell(string text, Color color) => new()
    {
        Text = text, FontSize = 12.5, Foreground = Paint(color), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0),
    };

    /// <summary>
    /// Tabela de linhas finas. Colunas: título e largura (menos de 20 = proporcional; de 20 para cima = pontos; 0 = do tamanho do conteúdo, igual em todas as linhas).
    /// </summary>
    private protected sealed class Table : StackPanel
    {
        private readonly (string Title, double Width)[] _columns;

        public Table(params (string Title, double Width)[] columns)
        {
            _columns = columns;
            SetIsSharedSizeScope(this, true);
            if (columns.All(c => c.Title.Length == 0)) return;
            Children.Add(new Border { Padding = new Thickness(12, 4, 12, 5), Child = Line(columns.Select(c => (UIElement)new TextBlock { Text = c.Title, FontSize = 11.5, Foreground = Res("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis }).ToArray()) });
        }

        private static void SetIsSharedSizeScope(UIElement e, bool value) => Grid.SetIsSharedSizeScope(e, value);
        private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

        private Grid Line(UIElement?[] cells)
        {
            var grid = new Grid();
            for (int i = 0; i < _columns.Length; i++)
            {
                double w = _columns[i].Width;
                var col = new ColumnDefinition { Width = w == 0 ? GridLength.Auto : w < 20 ? new GridLength(w, GridUnitType.Star) : new GridLength(w) };
                if (w == 0) col.SharedSizeGroup = "c" + i;
                grid.ColumnDefinitions.Add(col);
                if (i >= cells.Length || cells[i] is not { } cell) continue;
                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }
            return grid;
        }

        /// <param name="hot">Linha em destaque (pedido de ajuda): fundo e barra amarela.</param>
        public Border Row(UIElement?[] cells, bool hot = false, Action? click = null)
        {
            var row = new Border
            {
                MinHeight = 34, Padding = new Thickness(hot ? 9 : 12, 3, 12, 3), Child = Line(cells), Background = hot ? Paint(Yellow, 0x26) : Res("SurfaceBrush"),
                BorderBrush = hot ? Paint(Yellow) : Res("BorderBrush"), BorderThickness = new Thickness(hot ? 3 : 0, 0, 0, 1),
            };
            if (click is not null)
            {
                row.Cursor = System.Windows.Input.Cursors.Hand;
                row.MouseLeftButtonUp += (_, e) => { if (!e.Handled) click(); };
            }
            Children.Add(row);
            return row;
        }
    }

    /// <summary>Filtros de escolha única; o texto pode mudar a cada carga (com a contagem).</summary>
    private protected sealed class Filters : WrapPanel
    {
        private readonly Dictionary<string, Button> _buttons = new();
        public string Value { get; private set; }

        public Filters(string value, Action changed, params (string Key, string Text)[] options)
        {
            Value = value;
            foreach (var (key, text) in options)
            {
                string k = key;
                var b = new Button { Content = text, Padding = new Thickness(13, 6, 13, 6), FontSize = 12.5, Margin = new Thickness(0, 0, 6, 6) };
                b.Click += (_, _) => { Value = k; Mark(); changed(); };
                _buttons[key] = b;
                Children.Add(b);
            }
            Mark();
        }

        public void Set(string key) { Value = key; Mark(); }
        public void Text(string key, string text) => _buttons[key].Content = text;
        private void Mark()
        {
            foreach (var (key, b) in _buttons) b.Style = (Style)Application.Current.FindResource(key == Value ? "PrimaryButton" : "GhostButton");
            foreach (var b in _buttons.Values) { b.Padding = new Thickness(13, 6, 13, 6); b.FontSize = 12.5; }
        }
    }

    /// <summary>Busca à esquerda e filtros à direita.</summary>
    private protected static DockPanel Bar(UIElement search, UIElement filters)
    {
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(filters, Dock.Right);
        bar.Children.Add(filters);
        if (search is FrameworkElement f) f.Margin = new Thickness(0, 0, 10, 6);
        bar.Children.Add(search);
        return bar;
    }

    private protected UIElement Empty(string text) => new Border { Padding = new Thickness(12, 18, 12, 18), Child = Muted(text, 13) };

    private protected TextBlock Section(string title, int? count = null)
    {
        var t = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 12, 0, 2), Foreground = Paint(Yellow) };
        t.Inlines.Add(new System.Windows.Documents.Run(title));
        if (count is { } n) t.Inlines.Add(new System.Windows.Documents.Run("  " + n) { Foreground = Brush("MutedBrush") });
        return t;
    }

    // ------------------------------------------------------------ textos

    private protected static readonly CultureInfo Br = new("pt-BR");
    private protected static string Day(long? ms) => ms is { } v ? CentralRules.Local(v).ToString("dd/MM/yyyy", Br) : "—";
    private protected static string Ago(long ms, long now) => InviteClient.Ago(ms, now);

    private protected void TryPrint(Func<string> html, string name)
    {
        try { AdminPrint.Open(html(), name); SetStatus("Aberto no navegador. Uma cópia fica em Documentos › MB Extreme › Recibos.", "OkBrush"); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { SetStatus("Não foi possível guardar o arquivo: " + ex.Message, "BadBrush"); }
    }
}
