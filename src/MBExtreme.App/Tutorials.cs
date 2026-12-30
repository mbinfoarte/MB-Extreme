using System.Diagnostics;

namespace MBExtreme.UI;

/// <summary>Botão "?" de cada tela: abre a aba Tutoriais do site já na parte daquela tela (pelo módulo do menu).</summary>
internal static class Tutorials
{
    /// <summary>Módulo do menu → seção da página de tutoriais do site.</summary>
    private static readonly Dictionary<string, string> Sections = new(StringComparer.Ordinal)
    {
        ["home"] = "painel", ["live"] = "painel", ["hub-otimizar"] = "otimizar", ["hub-disks"] = "otimizar", ["hub-drivers"] = "otimizar", ["memory"] = "otimizar", ["hub-control"] = "controle", ["record"] = "gravacao", ["shorts"] = "gravacao",
        ["bench"] = "jogos", ["hub-games"] = "jogos", ["sysinfo"] = "meu-pc", ["hardware"] = "meu-pc", ["monitor-hz"] = "meu-pc", ["win11"] = "meu-pc", ["debloat"] = "programas", ["programs"] = "programas",
        ["postinstall"] = "formatacao", ["iso-create"] = "formatacao", ["reinstall"] = "formatacao", ["formatbackup"] = "formatacao", ["hub-seguranca"] = "seguranca", ["support"] = "suporte", ["remote"] = "suporte", ["service"] = "suporte", ["admin"] = "suporte", ["admin-live"] = "suporte", ["admin-site"] = "suporte", ["netcenter"] = "otimizar",
        ["hub-perif"] = "perifericos", ["wallpaper"] = "personalizacao", ["rgb"] = "personalizacao", ["fans"] = "personalizacao", ["license"] = "conta",
    };

    public static string SectionOf(string? key)
    {
        if (key is null) return "";
        if (Sections.TryGetValue(key, out var s)) return s;
        if (NavigationMap.PadSectionOf(key) is not null) return Sections["hub-control"];
        // tela dentro de um módulo de abas (ex.: "cleanup" está em Otimizar › Limpeza)
        foreach (var (hub, tabs) in NavigationMap.Hubs)
            if (tabs.Any(t => t.Key == key)) return SectionOf(hub);
        return "";
    }

    public static void Open(string? key)
    {
        string section = SectionOf(key);
        string url = MBExtreme.Core.AppInfo.SiteUrl + "/tutoriais" + (section.Length > 0 ? "#" + section : "");
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { /* sem navegador padrão */ }
    }
}
