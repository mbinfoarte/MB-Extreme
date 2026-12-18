using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MBExtreme.Core.Energy;

namespace MBExtreme.UI.Pages;

/// <summary>Relatório de consumo de energia do PC por semana e por mês: kWh, reais, horas ligado, gasto por dia e para onde foi a energia.</summary>
public sealed class EnergyReportPage : ToolPageBase
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Color Yellow = Color.FromRgb(0xFF, 0xC4, 0x00);
    private static readonly Color Estimated = Color.FromRgb(0x6B, 0x5A, 0x14);
    private static readonly Color Red = Color.FromRgb(0xFF, 0x5A, 0x5F);
    private static readonly Color Green = Color.FromRgb(0x34, 0xD1, 0x7A);
    private static readonly Color Blue = Color.FromRgb(0x4D, 0xA3, 0xFF);

    private EnergyPeriod _period = EnergyPeriod.Month(DateOnly.FromDateTime(DateTime.Now));
    private readonly Button _week = new(), _month = new(), _prev = new(), _next = new();
    private readonly TextBlock _label = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0), MinWidth = 150, TextAlignment = TextAlignment.Center };
    private readonly TextBox _tariff = new() { Width = 70, Padding = new Thickness(6, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly StackPanel _content = new();

    public EnergyReportPage() : base("Consumo de energia", "Quanto o PC gastou de energia por semana e por mês, em kWh e em reais.",
        "O MB Extreme mede o processador e a placa de vídeo uma vez por minuto enquanto está aberto, mesmo na bandeja. " +
        "Placa-mãe, memória, discos, ventoinhas e a perda da fonte não têm sensor: entram como estimativa. O monitor não entra na conta. " +
        "Quando o PC fica ligado com o programa fechado, essas horas usam o consumo médio medido. Para o valor exato da tomada, só com um medidor de tomada.")
    {
        Body.Children.Add(Toolbar());
        Body.Children.Add(_content);

        _week.Click += (_, _) => { _period = EnergyPeriod.Week(DateOnly.FromDateTime(DateTime.Now)); Render(); };
        _month.Click += (_, _) => { _period = EnergyPeriod.Month(DateOnly.FromDateTime(DateTime.Now)); Render(); };
        _prev.Click += (_, _) => { _period = _period.Previous(); Render(); };
        _next.Click += (_, _) => { _period = _period.Next(); Render(); };
        _tariff.LostFocus += (_, _) => ApplyTariff();
        _tariff.KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyTariff(); };

        EventHandler changed = (_, _) => Dispatcher.BeginInvoke(new Action(Render));
        Loaded += (_, _) => { AppServices.Energy.Changed += changed; Render(); };
        Unloaded += (_, _) => AppServices.Energy.Changed -= changed;
    }

    private UIElement Toolbar()
    {
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = false };
        _week.Content = "Semana";
        _month.Content = "Mês";
        _prev.Content = "‹";
        _next.Content = "›";
        foreach (var b in new[] { _week, _month }) { b.Padding = new Thickness(16, 6, 16, 6); b.MinHeight = 34; b.Margin = new Thickness(0, 0, 8, 0); }
        foreach (var b in new[] { _prev, _next }) { b.Style = (Style)FindResource("GhostButton"); b.Padding = new Thickness(12, 4, 12, 4); b.MinHeight = 34; }
        _prev.ToolTip = "Período anterior";
        _next.ToolTip = "Próximo período";

        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(_week);
        left.Children.Add(_month);
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
        nav.Children.Add(_prev);
        nav.Children.Add(_label);
        nav.Children.Add(_next);
        left.Children.Add(nav);
        DockPanel.SetDock(left, Dock.Left);
        bar.Children.Add(left);

        var price = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        price.Children.Add(new TextBlock { Text = "Preço do kWh: R$ ", VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("MutedBrush"), FontSize = 13 });
        price.Children.Add(_tariff);
        price.ToolTip = "O valor do kWh vem na sua conta de luz (com impostos).";
        DockPanel.SetDock(price, Dock.Right);
        bar.Children.Add(price);
        return bar;
    }

    private void ApplyTariff()
    {
        var text = _tariff.Text.Trim().Replace("R$", "").Replace('.', ',');
        if (double.TryParse(text, NumberStyles.Number, Br, out var value) && value > 0 && value < 50)
        {
            AppServices.Energy.SetTariff(value);
            SetStatus($"Preço do kWh salvo: R$ {value.ToString("0.00", Br)}.");
        }
        else SetStatus("Digite o preço do kWh como na conta de luz, por exemplo 0,90.", "WarnBrush");
        Render();
    }

    private void Render()
    {
        var report = AppServices.Energy.Report(_period);
        bool isMonth = _period.Kind == EnergyPeriodKind.Month;
        _week.Style = (Style)FindResource(isMonth ? "GhostButton" : "PrimaryButton");
        _month.Style = (Style)FindResource(isMonth ? "PrimaryButton" : "GhostButton");
        _label.Text = _period.Label;
        _next.IsEnabled = _period.End <= DateOnly.FromDateTime(DateTime.Now);   // não abre período futuro
        if (!_tariff.IsKeyboardFocusWithin) _tariff.Text = AppServices.Energy.Ledger.Data.TariffPerKwh.ToString("0.00", Br);

        _content.Children.Clear();
        _content.Children.Add(Kpis(report, isMonth));
        _content.Children.Add(ChartsRow(report, isMonth));
        _content.Children.Add(TipCard(report.Tip));
    }

    private UIElement Kpis(EnergyReport r, bool isMonth)
    {
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 4) };
        string change = r.ChangePercent is double p
            ? $"{(p >= 0 ? "▲" : "▼")} {Math.Abs(p):0}% que {_period.Previous().ShortLabel}"
            : "Sem período anterior para comparar";
        Color? changeColor = r.ChangePercent is double q ? (q >= 0 ? Red : Green) : null;
        grid.Children.Add(Kpi(isMonth ? "Gasto no mês" : "Gasto na semana", Kwh(r.Kwh), change, changeColor, null, new Thickness(0, 0, 6, 0)));
        grid.Children.Add(Kpi("Custo aproximado", Money(r.Cost),
            r.ProjectedCost is double proj ? $"Previsão {(isMonth ? "do mês" : "da semana")}: {Money(proj)}" : $"R$ {AppServices.Energy.Ledger.Data.TariffPerKwh.ToString("0.00", Br)} por kWh",
            null, Yellow, new Thickness(6, 0, 6, 0)));
        double perDay = r.DaysWithData > 0 ? r.Hours / r.DaysWithData : 0;
        grid.Children.Add(Kpi("Tempo ligado", Hours(r.Hours), r.HasData ? $"Média de {perDay.ToString("0.0", Br)} h por dia" : "Sem registro", null, null, new Thickness(6, 0, 6, 0)));
        grid.Children.Add(Kpi("Consumo médio", r.AverageWatts is double w ? $"{w:0} W" : "—", "Enquanto ligado, na tomada", null, null, new Thickness(6, 0, 0, 0)));
        return grid;
    }

    private Border Kpi(string title, string value, string sub, Color? subColor, Color? valueColor, Thickness margin)
    {
        var panel = new StackPanel();
        panel.Children.Add(Muted(title));
        panel.Children.Add(new TextBlock
        {
            Text = value, FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0),
            Foreground = valueColor is Color vc ? new SolidColorBrush(vc) : (Brush)FindResource("TextBrush"),
        });
        var s = Muted(sub);
        if (subColor is Color sc) s.Foreground = new SolidColorBrush(sc);
        s.Margin = new Thickness(0, 2, 0, 0);
        panel.Children.Add(s);
        var card = CardOf(panel);
        card.Margin = margin;
        return card;
    }

    private UIElement ChartsRow(EnergyReport r, bool isMonth)
    {
        var grid = new Grid { Margin = new Thickness(0, 12, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var chart = CardOf(DailyChart(r, isMonth));
        chart.Margin = new Thickness(0, 0, 6, 0);
        grid.Children.Add(chart);

        var split = CardOf(Split(r));
        split.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(split, 1);
        grid.Children.Add(split);
        return grid;
    }

    private UIElement DailyChart(EnergyReport r, bool isMonth)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Gasto por dia (kWh)", FontSize = 15, FontWeight = FontWeights.SemiBold });

        double max = Math.Max(0.1, r.Days.Max(d => d.Kwh));
        var bars = new Grid { Height = 170, Margin = new Thickness(0, 12, 0, 0) };
        var labels = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        var today = DateOnly.FromDateTime(DateTime.Now);
        for (int i = 0; i < r.Days.Count; i++)
        {
            var d = r.Days[i];
            bars.ColumnDefinitions.Add(new ColumnDefinition());
            labels.ColumnDefinitions.Add(new ColumnDefinition());

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(isMonth ? 2 : 10, 0, isMonth ? 2 : 10, 0), Background = Brushes.Transparent };
            double measured = Math.Max(0, d.Kwh - d.EstimatedKwh);
            if (d.EstimatedKwh > 0) stack.Children.Add(new Rectangle { Height = 160 * d.EstimatedKwh / max, Fill = new SolidColorBrush(Estimated), RadiusX = 2, RadiusY = 2 });
            if (measured > 0) stack.Children.Add(new Rectangle { Height = 160 * measured / max, Fill = new SolidColorBrush(Yellow), RadiusX = 2, RadiusY = 2 });
            if (d.Kwh <= 0) stack.Children.Add(new Rectangle { Height = 2, Fill = (Brush)FindResource("BorderBrush") });
            stack.ToolTip = d.Hours > 0.01
                ? $"{d.Date.ToString("dddd, dd/MM", Br)}\n{Kwh(d.Kwh)} · {Money(d.Kwh * AppServices.Energy.Ledger.Data.TariffPerKwh)}\n{Hours(d.Hours)} ligado" +
                  (d.EstimatedKwh > 0 ? $"\n{Kwh(d.EstimatedKwh)} estimado (programa fechado)" : "")
                : $"{d.Date.ToString("dddd, dd/MM", Br)}\nSem registro";
            Grid.SetColumn(stack, i);
            bars.Children.Add(stack);

            bool show = !isMonth || i % 3 == 0 || i == r.Days.Count - 1;
            var label = new TextBlock
            {
                Text = !show ? "" : isMonth ? d.Date.Day.ToString(Br) : $"{d.Date.ToString("ddd", Br).TrimEnd('.')} {d.Date.Day}",
                FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = d.Date == today ? new SolidColorBrush(Yellow) : Brush("MutedBrush"),
            };
            Grid.SetColumn(label, i);
            labels.Children.Add(label);
        }
        panel.Children.Add(new Border { Child = bars, BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1) });
        panel.Children.Add(labels);

        var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        legend.Children.Add(LegendItem(Yellow, "Medido"));
        legend.Children.Add(LegendItem(Estimated, "Estimado (programa fechado)"));
        panel.Children.Add(legend);
        return panel;
    }

    private UIElement LegendItem(Color color, string text)
    {
        var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0) };
        item.Children.Add(new Rectangle { Width = 10, Height = 10, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        item.Children.Add(new TextBlock { Text = text, FontSize = 12 });
        return item;
    }

    private UIElement Split(EnergyReport r)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Para onde foi a energia", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        double total = Math.Max(1e-9, r.Kwh);
        panel.Children.Add(SplitRow("Placa de vídeo", r.GpuKwh, total, Green));
        panel.Children.Add(SplitRow("Processador", r.CpuKwh, total, Red));
        panel.Children.Add(SplitRow("Resto do PC (estimado)", r.RestKwh, total, Blue));
        panel.Children.Add(SplitRow("Programa fechado (estimado)", r.EstimatedKwh, total, Estimated));
        var note = Muted("Placa-mãe, memória, discos, ventoinhas e a perda da fonte não têm sensor. Esse valor é estimado. O monitor não entra na conta.");
        note.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(note);
        return panel;
    }

    private UIElement SplitRow(string name, double kwh, double total, Color color)
    {
        double share = kwh / total;
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var head = new DockPanel();
        var value = new TextBlock { Text = $"{Kwh(kwh)} · {share * 100:0}%", FontSize = 13 };
        DockPanel.SetDock(value, Dock.Right);
        head.Children.Add(value);
        head.Children.Add(new TextBlock { Text = name, FontSize = 13 });
        panel.Children.Add(head);

        var track = new Grid { Height = 8, Margin = new Thickness(0, 4, 0, 0) };
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, share), GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - share), GridUnitType.Star) });
        var bg = new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x28)) };
        Grid.SetColumnSpan(bg, 2);
        track.Children.Add(bg);
        track.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(color) });
        panel.Children.Add(track);
        return panel;
    }

    private Border TipCard(string tip)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = "\uEA80", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 20, Foreground = new SolidColorBrush(Yellow), Margin = new Thickness(0, 2, 12, 0), VerticalAlignment = VerticalAlignment.Top });
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = "Dica para gastar menos", FontSize = 14, FontWeight = FontWeights.SemiBold });
        var body = Muted(tip, 13);
        body.Margin = new Thickness(0, 2, 0, 0);
        text.Children.Add(body);
        row.Children.Add(text);
        var card = CardOf(row);
        card.Margin = new Thickness(0, 12, 0, 0);
        card.BorderBrush = new SolidColorBrush(Yellow);
        card.BorderThickness = new Thickness(3, 1, 1, 1);
        return card;
    }

    internal static string Kwh(double v) => (v >= 10 ? v.ToString("0.0", Br) : v.ToString("0.00", Br)) + " kWh";

    internal static string Money(double v) => "R$ " + v.ToString("0.00", Br);

    private static string Hours(double h) => h >= 10 ? $"{h:0} h" : h >= 1 ? $"{h.ToString("0.0", Br)} h" : $"{h * 60:0} min";
}
