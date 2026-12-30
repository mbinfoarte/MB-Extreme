namespace MBExtreme.Core.Games;

/// <summary>O que o DLSS 5 encontra neste PC.</summary>
public enum Dlss5State { Ready, OldDriver, Later, NotSupported }

/// <summary>Jogo que traz o DLSS 5: por onde reconhecer e o primeiro driver que liga nele.</summary>
public sealed record Dlss5Game(string Key, string Title, string[] Exe, string MinDriver);

/// <summary>
/// DLSS 5 (DLSS Neural Rendering). Só o próprio jogo liga: aqui se confere a placa e o driver e se compara o FPS medido.
/// Jogos e drivers conferidos em 30/12/2026 (ver docs/PESQUISA-DADOS-HARDWARE-E-JOGOS.md).
/// </summary>
public static class Dlss5
{
    /// <summary>Nome da opção dentro do jogo.</summary>
    public const string OptionName = "DLSS Neural Rendering";

    public static IReadOnlyList<Dlss5Game> Games { get; } = new[]
    {
        new Dlss5Game("hogwarts", "Hogwarts Legacy", new[] { "HogwartsLegacy.exe" }, "621.14"),
        new Dlss5Game("nba2k27", "NBA 2K27", new[] { "NBA2K27.exe" }, "616.64"),
        new Dlss5Game("warthunder", "War Thunder", new[] { "aces.exe" }, "621.14"),
        new Dlss5Game("wherewindsmeet", "Where Winds Meet", new[] { "wwm.exe" }, "621.24"),
    };

    public static Dlss5Game? Find(string? gameName, string? exeName)
    {
        string exe = string.IsNullOrWhiteSpace(exeName) ? "" : exeName.Trim();
        if (exe.Length > 0 && !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe += ".exe";
        string name = GameDiscovery.Normalize(gameName ?? "");
        return Games.FirstOrDefault(g => g.Exe.Contains(exe, StringComparer.OrdinalIgnoreCase) || name.Length > 0 && name == GameDiscovery.Normalize(g.Title));
    }

    /// <summary>Versão do driver NVIDIA pela versão que o Windows mostra ("32.0.16.2114" → 621.14). Null = não deu para ler.</summary>
    public static decimal? DriverNumber(string? windowsVersion)
    {
        var parts = (windowsVersion ?? "").Trim().Split('.');
        if (parts.Length == 2 && decimal.TryParse(windowsVersion, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var plain)) return plain;
        if (parts.Length != 4 || !parts.All(p => p.Length > 0 && p.All(char.IsAsciiDigit))) return null;
        string digits = parts[2] + parts[3].PadLeft(4, '0');
        return digits.Length < 5 ? null : decimal.Parse(digits[^5..], System.Globalization.CultureInfo.InvariantCulture) / 100m;
    }

    public static Dlss5State StateFor(Dlss5Game game, string? gpuName, string? windowsDriver)
    {
        int generation = RtxCapability.FromName(gpuName)?.Generation ?? 0;
        if (generation is >= 40 and < 50) return Dlss5State.Later;
        if (generation < 50) return Dlss5State.NotSupported;
        // sem conseguir ler o driver não se afirma que está pronto
        return DriverNumber(windowsDriver) is { } have && have >= decimal.Parse(game.MinDriver, System.Globalization.CultureInfo.InvariantCulture)
            ? Dlss5State.Ready : Dlss5State.OldDriver;
    }

    /// <summary>Texto da caixa do jogo: situação, explicação e botão.</summary>
    public static (string Status, string Text, string Button) Texts(Dlss5State state) => state switch
    {
        Dlss5State.Ready => ("✓ Sua placa aceita", "Luz e materiais mais reais. Deixa o jogo mais pesado.", "Como ligar"),
        Dlss5State.OldDriver => ("Falta o driver", "Atualize o driver e volte aqui.", "Atualizar driver"),
        Dlss5State.Later => ("Ainda não", "A NVIDIA prometeu para depois, sem data.", "Ver minha placa"),
        _ => ("Não aceita", "O jogo roda normal, sem o DLSS 5.", "Ver minha placa"),
    };

    /// <summary>O que as duas medições dizem. Null enquanto faltar uma.</summary>
    public static string? Verdict(double? offFps, double? onFps)
    {
        if (offFps is not > 0 || onFps is not > 0) return null;
        double loss = Math.Round((1 - onFps.Value / offFps.Value) * 100);
        if (loss < 3) return "Ligado, o jogo ficou praticamente igual. Pode deixar ligado.";
        string slower = $"Ligado, o jogo ficou {loss:0}% mais lento";
        if (onFps >= 60) return slower + ", mas ainda acima de 60 FPS.";
        return slower + (offFps >= 60 ? " e caiu abaixo de 60 FPS. Melhor deixar desligado." : ". Melhor deixar desligado.");
    }
}
