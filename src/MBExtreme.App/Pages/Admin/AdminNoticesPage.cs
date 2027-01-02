using System.Windows;
using System.Windows.Controls;
using MBExtreme.Core.Licensing;
using MBExtreme.UI.Controls;

namespace MBExtreme.UI.Pages;

/// <summary>Conta › Notificações: pedidos de ajuda, assinaturas, cadastros, computadores novos e valores a receber.</summary>
public sealed class AdminNoticesPage : AdminPageBase
{
    private readonly ContentControl _list = new() { Focusable = false };
    private readonly Filters _filters;
    private CentralNotices? _data;

    public AdminNoticesPage() : base("Notificações", "Tudo que aconteceu com os seus clientes.", 60)
    {
        Action("Marcar tudo como lido", async (s, _) => { if (await DoAsync("noticesSeen", new { }, "Tudo lido.", s as Button)) await AdminPulse.CheckAsync(); });
        _filters = new Filters("todas", Render, ("todas", "Todas"), ("ajuda", "Pedidos de ajuda"), ("assinatura", "Assinaturas"), ("cadastro", "Cadastros"), ("computador", "Computadores"), ("receber", "A receber"));
        Body.Children.Add(_filters);
        Body.Children.Add(_list);
    }

    protected override async Task LoadAsync()
    {
        _data = await InviteApi.Central.CallAsync<CentralNotices>("notices");
        Render();
    }

    private void Render()
    {
        if (_data is not { } d) return;
        var items = d.Items.Where(n => _filters.Value == "todas" || n.Kind == _filters.Value).OrderByDescending(n => n.AtMs).ToList();
        if (items.Count == 0) { _list.Content = Empty("Nenhuma notificação aqui."); return; }
        var table = new Table(("", 26), ("", 7), ("", 92), ("", 120));
        foreach (var n in items)
        {
            bool fresh = n.AtMs > d.SeenAt;
            var text = new StackPanel { Margin = new Thickness(0, 4, 10, 5) };
            text.Children.Add(new TextBlock { Text = n.Title, FontSize = 13, FontWeight = fresh ? FontWeights.Bold : FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (n.Text.Length > 0) text.Children.Add(Muted(n.Text, 12));
            var color = n.Kind switch { "ajuda" or "receber" => Yellow, "assinatura" => Green, _ => System.Windows.Media.Color.FromRgb(0x6F, 0xB6, 0xFF) };
            var dot = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Paint(color), Opacity = fresh ? 1 : 0.35, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            table.Row(new UIElement?[] { dot, text, Cell(Ago(n.AtMs, d.Now), "MutedBrush"), Do(n) }, fresh && n.Kind == "ajuda");
        }
        _list.Content = table;
    }

    private Button? Do(CentralNotice n) => n.Kind switch
    {
        "ajuda" when n.DeviceId.Length > 0 => Mini("Conectar", () => _ = AdminSessions.ConnectByDeviceAsync(n.DeviceId), true),
        "computador" => Mini("Ver computador", () => MainWindow.Current?.OpenFromToast("adm-pcs")),
        "receber" => Mini("Ver recibo", () => MainWindow.Current?.OpenFromToast("adm-service")),
        _ when n.Uid.Length > 0 => Mini("Ver cliente", () => AdminCustomersPage.Open(n.Uid)),
        _ => null,
    };
}
