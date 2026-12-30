using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MBExtreme.Core.Apps;

/// <summary>Em que ponto está a instalação de um programa.</summary>
public enum InstallPhase { Queued, Preparing, Downloading, Waiting, Installing, Done, Failed }

/// <summary>
/// Andamento de um programa. Percent: 0 a 100 da fase atual (null = ainda não dá para saber). Estimated: a porcentagem é uma
/// estimativa por tempo, porque a maioria dos instaladores não informa quanto falta.
/// </summary>
public sealed record InstallProgress(InstallPhase Phase, double? Percent = null, bool Estimated = false, string Detail = "");

/// <summary>
/// Tela de texto em memória: recebe o que um console manda (texto e sequências de controle) e guarda as linhas como a pessoa as veria.
/// Serve para ler o andamento do winget, que só o mostra num console.
/// </summary>
public sealed class VtScreen(int columns, int rows)
{
    private readonly List<char[]> _lines = Enumerable.Range(0, rows).Select(_ => Blank(columns)).ToList();
    private readonly List<string> _scrolled = new();
    private int _row, _col;
    private string _pending = "";

    private static char[] Blank(int n) { var a = new char[n]; Array.Fill(a, ' '); return a; }

    /// <summary>Linhas na tela, sem os espaços do fim.</summary>
    public IReadOnlyList<string> Lines => _lines.Select(l => new string(l).TrimEnd()).ToList();

    /// <summary>Tudo o que apareceu, inclusive o que já rolou para fora da tela.</summary>
    public string AllText => string.Join("\n", _scrolled.Concat(Lines).Where(l => l.Length > 0));

    public void Write(string text)
    {
        text = _pending + text;
        _pending = "";
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\x1b')
            {
                int end = Escape(text, i);
                if (end < 0) { _pending = text.Length - i > 4096 ? "" : text[i..]; return; }   // sequência cortada: espera o resto
                i = end;
                continue;
            }
            switch (c)
            {
                case '\r': _col = 0; break;
                case '\n': LineFeed(); break;
                case '\b': _col = Math.Max(0, _col - 1); break;
                case '\t': _col = Math.Min(columns - 1, (_col / 8 + 1) * 8); break;
                default:
                    if (c < ' ') break;
                    if (_col >= columns) { _col = 0; LineFeed(); }
                    _lines[_row][_col++] = c;
                    break;
            }
        }
    }

    private void LineFeed()
    {
        if (_row < rows - 1) { _row++; return; }
        _scrolled.Add(new string(_lines[0]).TrimEnd());
        if (_scrolled.Count > 200) _scrolled.RemoveAt(0);
        _lines.RemoveAt(0);
        _lines.Add(Blank(columns));
    }

    /// <summary>Trata a sequência que começa em <paramref name="start"/>; devolve a posição do último caractere dela, ou -1 se veio pela metade.</summary>
    private int Escape(string s, int start)
    {
        int i = start + 1;
        if (i >= s.Length) return -1;
        if (s[i] == ']')   // OSC (título da janela, andamento do terminal): termina em BEL ou ESC \
        {
            for (int j = i + 1; j < s.Length; j++)
            {
                if (s[j] == '\a') return j;
                if (s[j] == '\x1b') return j + 1 < s.Length ? j + 1 : -1;
            }
            return -1;
        }
        if (s[i] is '(' or ')') return i + 1 < s.Length ? i + 1 : -1;   // escolha de alfabeto: mais um caractere
        if (s[i] != '[') return i;
        int e = i + 1;
        while (e < s.Length && s[e] is < '@' or > '~') e++;
        if (e >= s.Length) return -1;
        Control(s[(i + 1)..e], s[e]);
        return e;
    }

    private void Control(string args, char kind)
    {
        if (args.StartsWith('?')) return;
        var parts = args.Split(';');
        int Arg(int index, int fallback) => index < parts.Length && int.TryParse(parts[index], out int v) && v > 0 ? v : fallback;
        int n = Math.Min(Arg(0, 1), 10_000);
        int mode = parts[0] is "1" ? 1 : parts[0] is "2" ? 2 : parts[0] is "3" ? 3 : 0;
        int col = Math.Min(_col, columns - 1);
        switch (kind)
        {
            case 'A': _row = Math.Max(0, _row - n); break;
            case 'B': _row = Math.Min(rows - 1, _row + n); break;
            case 'C': _col = Math.Min(columns - 1, _col + n); break;
            case 'D': _col = Math.Max(0, _col - n); break;
            case 'E': _row = Math.Min(rows - 1, _row + n); _col = 0; break;
            case 'G': _col = Math.Min(columns, n) - 1; break;
            case 'd': _row = Math.Min(rows, n) - 1; break;
            case 'H' or 'f': _row = Math.Min(rows, n) - 1; _col = Math.Min(columns, Arg(1, 1)) - 1; break;
            case 'X': Clear(_row, col, Math.Min(columns, col + n)); break;
            case 'K': Clear(_row, mode == 0 ? col : 0, mode == 1 ? col + 1 : columns); break;
            case 'J':
                if (mode == 0) { Clear(_row, col, columns); for (int r = _row + 1; r < rows; r++) Clear(r, 0, columns); }
                else if (mode == 1) { for (int r = 0; r < _row; r++) Clear(r, 0, columns); Clear(_row, 0, col + 1); }
                else for (int r = 0; r < rows; r++) Clear(r, 0, columns);
                break;
        }
    }

    private void Clear(int row, int from, int to) => Array.Fill(_lines[row], ' ', from, Math.Max(0, to - from));
}

/// <summary>Lê o andamento do winget na tela (qualquer idioma: usa os números e a barra, não as frases).</summary>
public sealed class WingetProgressReader(string packageId)
{
    // "  ██████████▒▒▒▒  12.5 MB / 98.0 MB"
    private static readonly Regex Bytes = new(@"([\d.,]+)\s*(B|KB|MB|GB|TB)\s*/\s*([\d.,]+)\s*(B|KB|MB|GB|TB)\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex Percent = new(@"^\s*[\u2588-\u258F\u2592 ]*\s(\d{1,3})\s?%\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex WaitingOther = new(@"^\s*[-\\|/]\s+(Waiting for another|Aguardando a conclus|A aguardar|Esperando a que)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private bool _found, _downloaded;
    private DateTimeOffset? _installStart;

    /// <summary>Tamanho do que foi baixado, em bytes (0 = ainda não se sabe).</summary>
    public double TotalBytes { get; private set; }

    public InstallProgress Read(IReadOnlyList<string> lines, DateTimeOffset now)
    {
        // antes de aparecer "Nome [Id]", qualquer barra é da atualização da lista de programas, não do programa
        if (!_found) _found = lines.Any(l => l.Contains("[" + packageId + "]", StringComparison.OrdinalIgnoreCase));
        if (!_found) return new InstallProgress(InstallPhase.Preparing);

        string last = lines.LastOrDefault(l => l.Trim().Length > 0) ?? "";
        if (Bytes.Match(last) is { Success: true } b)
        {
            double done = Size(b.Groups[1].Value, b.Groups[2].Value), total = Size(b.Groups[3].Value, b.Groups[4].Value);
            if (total > 0)
            {
                TotalBytes = total;
                _installStart = null;
                _downloaded = done >= total;
                double pct = Math.Clamp(100 * done / total, 0, 100);
                if (!_downloaded) pct = Math.Min(pct, 99);
                return new InstallProgress(InstallPhase.Downloading, pct, Detail: $"{Text(done)} de {Text(total)}");
            }
        }
        if (WaitingOther.IsMatch(last)) { _installStart = null; return new InstallProgress(InstallPhase.Waiting); }
        if (Percent.Match(last) is { Success: true } p && double.TryParse(p.Groups[1].Value, out double real))
            return new InstallProgress(InstallPhase.Installing, Math.Min(real, 99));   // 100% só quando o winget confirma que terminou
        if (!_downloaded) return new InstallProgress(InstallPhase.Preparing);
        _installStart ??= now;
        return new InstallProgress(InstallPhase.Installing, Estimate(now - _installStart.Value, TotalBytes), Estimated: true);
    }

    /// <summary>Estimativa por tempo e tamanho: anda rápido no começo, cada vez mais devagar, e nunca passa de 95% sem ter terminado.</summary>
    public static double Estimate(TimeSpan elapsed, double totalBytes)
    {
        double typical = 6 + Math.Min(totalBytes / (1024 * 1024) / 8, 120);
        return 95 * (1 - Math.Exp(-Math.Max(0, elapsed.TotalSeconds) / typical));
    }

    private static double Size(string number, string unit)
    {
        if (!double.TryParse(number.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return 0;
        return v * Math.Pow(1024, unit switch { "KB" => 1, "MB" => 2, "GB" => 3, "TB" => 4, _ => 0 });
    }

    private static string Text(double bytes)
    {
        double mb = bytes / (1024 * 1024);
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        return mb >= 1024 ? (mb / 1024).ToString("0.0", pt) + " GB" : mb >= 10 ? mb.ToString("0", pt) + " MB" : mb.ToString("0.0", pt) + " MB";
    }
}
