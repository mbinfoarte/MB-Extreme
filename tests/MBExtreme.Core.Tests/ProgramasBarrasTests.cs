using MBExtreme.Core.Apps;
using MBExtreme.Core.Operations;
using MBExtreme.Core.Windows;
using Xunit;

namespace MBExtreme.Core.Tests;

public class ProgramasBarrasTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private const string Bar = "██████████▒▒▒▒▒▒▒▒▒▒▒▒▒▒▒▒▒▒▒▒";

    [Fact]
    public void Le_download_e_instalacao_na_ordem()
    {
        var screen = new VtScreen(200, 60);
        var reader = new WingetProgressReader("VideoLAN.VLC");
        InstallProgress Read(string text, double seconds = 0) { screen.Write(text); return reader.Read(screen.Lines, T0.AddSeconds(seconds)); }

        // barra da lista de programas, antes de achar o programa: não é o download dele
        Assert.Equal(InstallPhase.Preparing, Read($"\x1b[?25l\x1b[2J\x1b[H\r  {Bar}  1.00 MB / 5.00 MB").Phase);
        Assert.Equal(InstallPhase.Preparing, Read("\x1b[2K\rEncontrado VLC media player [VideoLAN.VLC] Versão 3.0.21\r\nBaixando https://x\r\n").Phase);
        var d = Read($"\r  {Bar}  10.0 MB / 40.0 MB\x1b]9;4;1;25\x1b\\");
        Assert.Equal((InstallPhase.Downloading, 25d, "10 MB de 40 MB"), (d.Phase, d.Percent!.Value, d.Detail));
        // o console só manda o que mudou: anda o cursor e troca os números
        d = Read("\x1b[3;35H20\x1b[3;54H");
        Assert.Equal(50, d.Percent!.Value, 1);
        Assert.Equal(100, Read("\x1b[3;35H40").Percent);
        var i = Read("\r\nHash verificado\r\nIniciando a instalação...\r\n   -", 2);
        Assert.Equal((InstallPhase.Installing, true), (i.Phase, i.Estimated));
        Assert.Equal(0, i.Percent!.Value, 1);
        var later = Read("\r   \\", 12);
        Assert.InRange(later.Percent!.Value, 20, 95);
        Assert.Equal(InstallPhase.Waiting, Read("\r   | Aguardando a conclusão de outra instalação/desinstalação...", 13).Phase);
        // quando o instalador informa de verdade, vale o número dele, e nunca 100 antes do fim
        var real = Read($"\x1b[2K\r  {Bar}  100%", 14);
        Assert.Equal((InstallPhase.Installing, 99d, false), (real.Phase, real.Percent!.Value, real.Estimated));
    }

    [Fact]
    public void Sequencia_cortada_entre_duas_leituras_nao_suja_a_tela()
    {
        var s = new VtScreen(20, 2);
        s.Write("abc\x1b[");
        s.Write("2Kxyz\x1b]0;tit");
        s.Write("ulo\a!");
        Assert.Equal("   xyz!", s.Lines[0]);
        s.Write("\r\n1\r\n2");
        Assert.Equal(new[] { "1", "2" }, s.Lines);
        Assert.Equal("   xyz!\n1\n2", s.AllText);
    }

    [Fact]
    public void Estimativa_so_sobe_e_nunca_chega_a_100()
    {
        double last = -1;
        for (int t = 0; t < 3600; t += 5)
        {
            double v = WingetProgressReader.Estimate(TimeSpan.FromSeconds(t), 90e6);
            Assert.True(v >= last && v <= 95);
            last = v;
        }
    }

    [Fact]
    public void Argumentos_do_winget()
    {
        Assert.Equal("winget", WingetService.Arguments("install", "7zip.7zip")[^1]);
        Assert.Contains("msstore", WingetService.Arguments("install", "9NKSQGP7F2NH", store: true));
        Assert.Equal(new[] { "--architecture", "x86" }, WingetService.Arguments("install", "Python.Python.3.14", "x86").TakeLast(2));
        Assert.DoesNotContain("--source", WingetService.Arguments("upgrade", "7zip.7zip"));
        Assert.Throws<ArgumentException>(() => WingetService.Arguments("install", "a b"));
        Assert.Throws<ArgumentException>(() => WingetService.Arguments("install", "7zip.7zip", "x86 & calc"));
        Assert.Equal("winget.exe \"a b\" \"c\\\"d\" e\\", PseudoConsole.CommandLine("winget.exe", new[] { "a b", "c\"d", "e\\" }));
    }

    [Fact]
    public void Catalogo_sem_repetir_e_categorias_em_ordem()
    {
        var pt = StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true);
        Assert.Equal(AppCatalog.Categories.OrderBy(c => c, pt), AppCatalog.Categories);
        Assert.Equal(AppCatalog.All.Count, AppCatalog.All.Select(a => a.Key).Distinct().Count());
        Assert.Equal(AppCatalog.All.Count, AppCatalog.All.Select(a => a.Title).Distinct().Count());
        Assert.All(AppCatalog.Categories, c => Assert.Contains(AppCatalog.All, a => a.Category == c));
        Assert.All(AppCatalog.SiteOnly, a => Assert.StartsWith("https://", a.Url));
        Assert.All(AppCatalog.Kits, k => Assert.All(AppCatalog.InKit(k.Key), a => Assert.True(!a.Store && a.Arch == "" && AppCatalog.Common.Contains(a))));
        // programa só da Loja precisa estar marcado, senão o winget procura no lugar errado (e o contrário também)
        Assert.All(AppCatalog.All, a => Assert.Equal(System.Text.RegularExpressions.Regex.IsMatch(a.Id, "^(9|XP)[A-Z0-9]{10,12}$"), a.Store));
        Assert.Empty(AppCatalog.IdsIn("Opera GX  Opera.OperaGX  1.0  winget", new[] { "Opera.Opera" }));
    }

    private sealed class Fake(string id, Func<OperationResult> run) : IOperation
    {
        public OperationInfo Info { get; } = new(id, OperationKind.Program, id);
        public OperationResult Execute(IProgress<string>? progress, CancellationToken ct) => run();
    }

    [Fact]
    public void Tres_ao_mesmo_tempo_todos_registrados_e_um_erro_nao_para_os_outros()
    {
        string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var journal = new OperationJournal(folder);
            var queue = new OperationQueue(journal);
            int now = 0, max = 0;
            object gate = new();
            var ops = Enumerable.Range(0, 7).Select(n => (IOperation)new Fake("p" + n, () =>
            {
                lock (gate) max = Math.Max(max, ++now);
                Assert.Throws<InvalidOperationException>(() => queue.Run(Array.Empty<IOperation>()));
                Thread.Sleep(60);
                lock (gate) now--;
                return n == 2 ? throw new IOException("falhou") : OperationResult.Ok("ok");
            })).ToList();
            var results = queue.RunTogether(ops, 3);
            Assert.Equal(3, max);
            Assert.Equal(ops, results.Select(r => r.Operation));
            Assert.Equal(6, results.Count(r => r.State == OperationState.Succeeded));
            Assert.Equal(OperationState.Failed, results[2].State);
            Assert.Equal(7, journal.Load().Count);
            Assert.False(queue.IsBusy);
        }
        finally { Directory.Delete(folder, true); }
    }
}

public class MenuTrilhoTests
{
    [Fact]
    public void Areas_do_trilho_cobrem_todos_os_modulos_uma_vez()
    {
        var areas = MBExtreme.UI.NavigationMap.Areas;
        Assert.Equal(new[] { "Criar", "Internet", "Jogos", "Manutenção", "Meu PC", "Conta" }, areas.Select(a => a.Short));
        Assert.Equal(MBExtreme.UI.NavigationMap.Sidebar.SelectMany(s => s.Items).Select(i => i.Key),
            new[] { "home", "live" }.Concat(areas.Take(5).SelectMany(a => a.Items).Select(i => i.Key)).Concat(MBExtreme.UI.NavigationMap.RailLinks.Select(i => i.Key)).Concat(areas[^1].Items.Select(i => i.Key)));
        Assert.Null(MBExtreme.UI.NavigationMap.AreaOf("home"));
        Assert.Null(MBExtreme.UI.NavigationMap.AreaOf(null));
        Assert.Equal("Manutenção", MBExtreme.UI.NavigationMap.AreaOf(MBExtreme.UI.NavigationMap.SideKeyOf("cleanup"))!.Title);
        // dentro de uma área, dois módulos não usam o mesmo ícone
        Assert.All(areas, a => Assert.Equal(a.Items.Count, a.Items.Select(i => i.Icon).Distinct().Count()));
    }

    [Theory]
    [InlineData(1)] [InlineData(3)] [InlineData(4)] [InlineData(20)]
    public void Colunas_equilibradas_sem_mudar_a_ordem(int columns)
    {
        var heights = AppCatalog.Categories.Select(c => 2 + AppCatalog.All.Count(a => a.Category == c)).ToList();
        var split = ColumnLayout.Split(heights, columns);
        Assert.Equal(split.OrderBy(x => x), split);
        Assert.InRange(split[^1], 0, columns - 1);
        int tallest = heights.Select((h, i) => (h, c: split[i])).GroupBy(x => x.c).Max(g => g.Sum(x => x.h));
        Assert.True(tallest <= heights.Sum() / columns + heights.Max());
        Assert.Empty(ColumnLayout.Split(Array.Empty<int>(), 3));
    }
}
