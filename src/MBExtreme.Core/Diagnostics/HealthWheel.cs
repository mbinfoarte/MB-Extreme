using System.Globalization;

namespace MBExtreme.Core.Diagnostics;

/// <summary>Situação de um item da roda da saúde (cor do círculo e do texto).</summary>
public enum WheelState { Pending, Ok, Attention, Bad, Unverified }

/// <summary>Botão principal de um item da roda: corrigir sozinho, abrir a tela que resolve, ou nenhum.</summary>
public enum NodeMain { None, Fix, Resolve }

/// <summary>O que aparece embaixo do nome de um item depois da análise.</summary>
public sealed record NodeActions(NodeMain Main, string? Page, bool CanIgnore, bool CanShowAgain, IReadOnlyList<Finding> Open, IReadOnlyList<Finding> Ignored)
{
    public static NodeActions Nothing { get; } = new(NodeMain.None, null, false, false, Array.Empty<Finding>(), Array.Empty<Finding>());
}

/// <summary>Botão do centro da roda.</summary>
public enum CenterAction { Analyze, Fix, Stop, None }

/// <summary>Onde fica um item na roda: posição do centro do círculo e de que lado vai o nome (-1 esquerda, 1 direita).</summary>
public readonly record struct WheelSpot(double X, double Y, int LabelSide, bool Vertical);

/// <summary>
/// Regras da roda da saúde do Painel: nomes curtos, ordem (alfabética, do topo no sentido do relógio), situação de cada
/// verificação e a posição de cada item em volta do anel central. Só cálculo, sem tela.
/// </summary>
public static class HealthWheel
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly Dictionary<string, string> Short = new()
    {
        ["clock"] = "Data e hora",
        ["disk-health"] = "Saúde dos discos",
        ["disk-space"] = "Espaço nos discos",
        ["junk"] = "Arquivos temporários",
        ["optimize-task"] = "Otimização dos discos",
        ["reboot"] = "Reinício pendente",
        ["restore"] = "Pontos de restauração",
        ["security"] = "Proteção do Windows",
        ["startup"] = "Início com o Windows",
        ["trim"] = "TRIM dos SSDs",
        ["tweaks"] = "Ajustes recomendados",
        ["windows-update"] = "Windows Update",
    };

    /// <summary>Nome curto para caber na roda (o nome completo continua na dica e no detalhe).</summary>
    public static string ShortTitle(string checkId, string title) => Short.TryGetValue(checkId, out var s) ? s : title;

    /// <summary>Só as verificações rápidas, em ordem alfabética pelo nome curto: a análise roda nessa ordem e o raio anda no sentido do relógio.</summary>
    public static IReadOnlyList<IDiagnosticCheck> Order(IEnumerable<IDiagnosticCheck> checks) =>
        checks.Where(c => c.Depth == CheckDepth.Quick)
              .OrderBy(c => ShortTitle(c.Id, c.Title), StringComparer.Create(PtBr, ignoreCase: true))
              .ToList();

    private static IEnumerable<Finding> Open(CheckRun run, ISet<string> ignored) =>
        run.Findings.Where(f => f.Severity >= Severity.Info && !ignored.Contains(f.Id));

    /// <summary>Vermelho com problema, amarelo com atenção ou informação, verde sem nada, cinza quando não deu para verificar.</summary>
    public static WheelState StateOf(CheckRun run, ISet<string> ignored)
    {
        if (run.Status is CheckStatus.Unavailable or CheckStatus.Error or CheckStatus.Cancelled) return WheelState.Unverified;
        var open = Open(run, ignored).ToList();
        if (open.Any(f => f.Severity >= Severity.Problem)) return WheelState.Bad;
        return open.Count > 0 ? WheelState.Attention : WheelState.Ok;
    }

    /// <summary>A linha curta embaixo do nome: o achado mais grave, "Ignorado", "Não verificado" ou "Tudo certo".</summary>
    public static string StatusOf(CheckRun run, ISet<string> ignored)
    {
        if (run.Status is CheckStatus.Unavailable or CheckStatus.Error or CheckStatus.Cancelled) return "Não verificado";
        var worst = Open(run, ignored).OrderByDescending(f => f.Severity).FirstOrDefault();
        if (worst is not null) return Trim(worst.Title, 30);
        return run.Findings.Any(f => f.Severity >= Severity.Info && ignored.Contains(f.Id)) ? "Ignorado" : "Tudo certo";
    }

    /// <summary>Achados que o "Corrigir" do centro resolve sozinho: problemas e atenções com correção automática, menos os ignorados.</summary>
    public static IReadOnlyList<Finding> CenterFixes(IEnumerable<CheckRun?> runs, ISet<string> ignored) =>
        runs.Where(r => r is not null).SelectMany(r => r!.Findings)
            .Where(f => f.IsProblem && f.Fix?.IsAutomatic == true && !ignored.Contains(f.Id)).ToList();

    /// <summary>
    /// Botão do centro: Parar durante a análise, nada durante a correção, Corrigir quando há o que corrigir sozinho e Analisar no resto.
    /// </summary>
    public static CenterAction Center(bool analyzing, bool fixing, int centerFixes) =>
        analyzing ? CenterAction.Stop : fixing ? CenterAction.None : centerFixes > 0 ? CenterAction.Fix : CenterAction.Analyze;

    /// <summary>Ações de um item: Corrigir (se o MB resolve sozinho) ou Resolver (abre a tela certa), Ignorar, ou Mostrar de novo.</summary>
    public static NodeActions ActionsOf(CheckRun run, ISet<string> ignored)
    {
        var all = run.Findings.Where(f => f.Severity >= Severity.Info).ToList();
        var open = all.Where(f => !ignored.Contains(f.Id)).ToList();
        var hidden = all.Where(f => ignored.Contains(f.Id)).ToList();
        if (open.Count == 0) return hidden.Count == 0 ? NodeActions.Nothing : NodeActions.Nothing with { CanShowAgain = true, Ignored = hidden };
        var main = open.Any(f => f.Fix?.IsAutomatic == true) ? NodeMain.Fix : NodeMain.None;
        string? page = open.Select(f => f.Fix?.Page).FirstOrDefault(p => p is not null);
        if (main == NodeMain.None && page is not null) main = NodeMain.Resolve;
        return new NodeActions(main, page, true, hidden.Count > 0, open, hidden);
    }

    /// <summary>Corta com reticências para caber numa linha.</summary>
    public static string Trim(string text, int max) => text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";

    /// <summary>
    /// Posições em volta do centro (do topo, no sentido do relógio): um item em cima, a metade dos outros à direita (de cima para
    /// baixo), um embaixo e o resto à esquerda (de baixo para cima). O centro fica em <see cref="Center"/>.
    /// </summary>
    public static IReadOnlyList<WheelSpot> Place(int count, double width, double height)
    {
        var spots = new List<WheelSpot>(count);
        if (count <= 0) return spots;
        var (cx, cy) = Center(width, height);
        double side = Math.Max(185, cx - Math.Min(width * 0.36, 380));
        double top = 62, bottom = height - 112;
        spots.Add(new WheelSpot(cx, top, 1, true));
        int rest = count - 1;
        bool hasBottom = count >= 4;
        if (hasBottom) rest--;
        int right = (rest + 1) / 2, left = rest - right;
        foreach (double y in Column(right, height)) spots.Add(new WheelSpot(width - side, y, 1, false));
        if (hasBottom) spots.Add(new WheelSpot(cx, bottom, 1, true));
        foreach (double y in Column(left, height).Reverse()) spots.Add(new WheelSpot(side, y, -1, false));
        return spots;
    }

    /// <summary>Centro da roda (um pouco acima do meio, para sobrar espaço para o item de baixo e o nome dele).</summary>
    public static (double X, double Y) Center(double width, double height) => (width / 2, height / 2 - 10);

    private static IEnumerable<double> Column(int n, double height)
    {
        if (n == 1) { yield return height / 2 - 10; yield break; }
        for (int k = 0; k < n; k++) yield return height * (0.15 + k * 0.64 / (n - 1));
    }
}
