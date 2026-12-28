namespace MBExtreme.Core.Settings;

/// <summary>Retângulo na tela, em pixels de verdade.</summary>
public readonly record struct ScreenRect(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
}

/// <summary>
/// Contas do widget: onde ele fica (na barra de tarefas, fixo num canto ou solto), o que cabe nele e para que lado o painel abre.
/// Sem nada da interface, para testar em qualquer sistema.
/// </summary>
public static class WidgetLayout
{
    public const string Taskbar = "barra", Corner = "canto", Free = "solto";
    public const string TopLeft = "se", TopRight = "sd", BottomLeft = "ie", BottomRight = "id";
    public const string Health = "saude", Ram = "ram", Cpu = "cpu", Disk = "disco", Net = "rede";

    /// <summary>Itens na ordem em que aparecem. Quando falta espaço, saem do fim para o começo.</summary>
    public static IReadOnlyList<(string Key, string Title, double Width)> Items { get; } = new[]
    {
        (Health, "Saúde", 46d), (Ram, "RAM", 66d), (Cpu, "CPU", 66d), (Disk, "Disco", 72d), (Net, "Rede", 98d),
    };

    public static string Mode(string? mode) => mode is Corner or Free ? mode : Taskbar;

    /// <summary>Itens que cabem em <paramref name="available"/> (já sem as margens e a setinha). O primeiro escolhido fica sempre.</summary>
    public static IReadOnlyList<string> Fit(IReadOnlyCollection<string> chosen, double available)
    {
        var list = Items.Where(i => chosen.Contains(i.Key)).ToList();
        while (list.Count > 1 && list.Sum(i => i.Width) > available) list.RemoveAt(list.Count - 1);
        return list.Select(i => i.Key).ToList();
    }

    public static double WidthOf(IEnumerable<string> items) => Items.Where(i => items.Contains(i.Key)).Sum(i => i.Width);

    /// <summary>
    /// Espaço livre da barra de tarefas à esquerda do relógio: o mais à direita onde cabe <paramref name="want"/>;
    /// se nenhum serve, o mais largo. <paramref name="occupied"/> são os botões da barra (início e fim de cada um).
    /// </summary>
    public static (double Left, double Right) FreeGap(double barLeft, double trayLeft, IEnumerable<(double Left, double Right)> occupied, double want)
    {
        var gaps = new List<(double Left, double Right)>();
        double at = barLeft;
        foreach (var (l, r) in occupied.Where(o => o.Left < trayLeft).OrderBy(o => o.Left))
        {
            if (l > at) gaps.Add((at, l));
            at = Math.Max(at, r);
        }
        if (trayLeft > at) gaps.Add((at, trayLeft));
        if (gaps.Count == 0) return (trayLeft, trayLeft);
        for (int i = gaps.Count - 1; i >= 0; i--)
            if (gaps[i].Right - gaps[i].Left >= want) return gaps[i];
        return gaps.MaxBy(g => g.Right - g.Left);
    }

    /// <summary>Canto escolhido, dentro da área livre (sem a barra de tarefas).</summary>
    public static (double X, double Y) InCorner(ScreenRect work, string? corner, double width, double height, double margin) =>
        (corner is TopLeft or BottomLeft ? work.Left + margin : work.Right - width - margin,
         corner is TopLeft or TopRight ? work.Top + margin : work.Bottom - height - margin);

    /// <summary>Puxa para dentro da área livre o que ficou fora (monitor desligado, resolução menor).</summary>
    public static (double X, double Y) Inside(ScreenRect work, double x, double y, double width, double height) =>
        (Math.Max(work.Left, Math.Min(x, work.Right - width)), Math.Max(work.Top, Math.Min(y, work.Bottom - height)));

    /// <summary>Painel do widget: abre para cima; sem espaço, para baixo. Nunca sai da área livre, então não cobre a barra de tarefas.</summary>
    public static (double X, double Y) Panel(ScreenRect widget, ScreenRect work, double width, double height, double gap)
    {
        double y = widget.Top - gap - height;
        if (y < work.Top) y = widget.Bottom + gap;
        return Inside(work, widget.Right - width, y, width, height);
    }

    public static bool Covers(ScreenRect window, ScreenRect monitor) =>
        window.Left <= monitor.Left && window.Top <= monitor.Top && window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
}
