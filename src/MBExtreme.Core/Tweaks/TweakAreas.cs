namespace MBExtreme.Core.Tweaks;

/// <summary>O que falta depois de aplicar para o ajuste valer.</summary>
public enum AfterApply { None, Explorer, SignOut, Restart }

/// <summary>Parte do Windows em que o ajuste mexe, como nas Configurações do Windows (usada na Pós-formatação e na tela Otimizações).</summary>
public enum TweakArea
{
    Appearance, Apps, Storage, Taskbar, Performance, Energy, Explorer, Boot, Ai, Permissions, Privacy, Ads, Network, Security, Services, Input, WindowsUpdate,
}

public static class TweakAreas
{
    /// <summary>Áreas com o título na tela, em ordem alfabética do título.</summary>
    public static IReadOnlyList<(TweakArea Area, string Title)> All { get; } = new (TweakArea, string)[]
    {
        (TweakArea.Appearance, "Aparência e uso"),
        (TweakArea.Apps, "Apps"),
        (TweakArea.Storage, "Armazenamento"),
        (TweakArea.Taskbar, "Barra de tarefas e Iniciar"),
        (TweakArea.Performance, "Desempenho e jogos"),
        (TweakArea.Energy, "Energia"),
        (TweakArea.Explorer, "Explorador de Arquivos"),
        (TweakArea.Boot, "Inicialização e desligamento"),
        (TweakArea.Ai, "Inteligência artificial do Windows"),
        (TweakArea.Permissions, "Permissões dos apps"),
        (TweakArea.Privacy, "Privacidade"),
        (TweakArea.Ads, "Propaganda e sugestões"),
        (TweakArea.Network, "Rede e internet"),
        (TweakArea.Security, "Segurança"),
        (TweakArea.Services, "Serviços"),
        (TweakArea.Input, "Teclado e mouse"),
        (TweakArea.WindowsUpdate, "Windows Update"),
    };

    public static string Title(TweakArea area) => All.First(a => a.Area == area).Title;

    private static readonly Dictionary<string, TweakArea> ById = new(StringComparer.Ordinal)
    {
        ["game-driver-updates"] = TweakArea.WindowsUpdate,
        ["perf-power-ultimate"] = TweakArea.Energy,
        ["perf-power-throttling-off"] = TweakArea.Energy,
        ["perf-vbs-off"] = TweakArea.Security,
        ["priv-ads"] = TweakArea.Ads,
        ["priv-copilot"] = TweakArea.Ai,
        ["priv-recall"] = TweakArea.Ai,
        ["priv-widgets"] = TweakArea.Taskbar,
        ["priv-news-interests"] = TweakArea.Taskbar,
        ["priv-lockscreen-tips"] = TweakArea.Ads,
        ["priv-start-promos"] = TweakArea.Ads,
        ["priv-explorer-ads"] = TweakArea.Ads,
        ["priv-smartscreen"] = TweakArea.Security,
        ["visual-taskbar-small"] = TweakArea.Taskbar,
        ["visual-menu-delay"] = TweakArea.Performance,
        ["visual-animations"] = TweakArea.Performance,
        ["qol-notifications-off"] = TweakArea.Apps,
        ["qol-insider-hide"] = TweakArea.WindowsUpdate,
        ["qol-tray-icons"] = TweakArea.Taskbar,
        ["qol-photo-viewer"] = TweakArea.Apps,
        ["proc-consumer-features"] = TweakArea.Ads,
        ["proc-delivery-optimization"] = TweakArea.WindowsUpdate,
        ["proc-wpbt"] = TweakArea.Security,
        ["proc-device-companion"] = TweakArea.Apps,
        ["proc-endtask-taskbar"] = TweakArea.Taskbar,
        ["proc-svchost-split"] = TweakArea.Performance,
        ["proc-updater-tasks"] = TweakArea.Apps,
    };

    /// <summary>Área do ajuste: a definida nele, a da lista acima, a do começo do id ou a da categoria.</summary>
    public static TweakArea Of(Tweak t)
    {
        if (t.Area is { } area) return area;
        if (ById.TryGetValue(t.Id, out area)) return area;
        if (t.Id.StartsWith("perf-svc-", StringComparison.Ordinal) || t.Id.StartsWith("proc-svc-", StringComparison.Ordinal)) return TweakArea.Services;
        if (t.Id.StartsWith("power-", StringComparison.Ordinal)) return TweakArea.Energy;
        if (t.Id.StartsWith("qol-explorer", StringComparison.Ordinal) || t.Id is "qol-classic-context-menu" or "qol-shortcut-suffix" or "qol-show-extensions") return TweakArea.Explorer;
        return t.Category switch
        {
            TweakCategory.Performance or TweakCategory.Gaming => TweakArea.Performance,
            TweakCategory.Network => TweakArea.Network,
            TweakCategory.Privacy => TweakArea.Privacy,
            TweakCategory.Peripherals => TweakArea.Input,
            TweakCategory.Boot => TweakArea.Boot,
            TweakCategory.Storage => TweakArea.Storage,
            _ => TweakArea.Appearance,
        };
    }

    /// <summary>Aviso curto embaixo do ajuste ("" quando vale na hora).</summary>
    public static string AfterText(AfterApply after) => after switch
    {
        AfterApply.Explorer => "reinicia o Explorer",
        AfterApply.SignOut => "vale depois de sair e entrar",
        AfterApply.Restart => "vale depois de reiniciar",
        _ => "",
    };

    /// <summary>Selo de risco com o nome da tela: Seguro, Moderado ou Avançado.</summary>
    public static string RiskSeal(TweakRisk risk) => risk switch
    {
        TweakRisk.Low => "Seguro",
        TweakRisk.Medium => "Moderado",
        _ => "Avançado",
    };
}
