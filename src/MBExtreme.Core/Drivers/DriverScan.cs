using System.Globalization;
using MBExtreme.Core.Diagnostics;

namespace MBExtreme.Core.Drivers;

/// <summary>Tipo de peça na roda da tela Drivers e BIOS.</summary>
public sealed record DriverCategory(string Id, string Title, string Glyph);

/// <summary>Driver que falta (aparelho sem driver ou com defeito) ou atualização disponível.</summary>
public enum DriverItemKind { Missing, Update }

/// <summary>De onde vem o driver: Windows Update, servidor oficial da NVIDIA, ou nenhum (só a página oficial).</summary>
public enum DriverSource { WindowsUpdate, Nvidia, None }

/// <summary>Uma linha da lista depois de verificar.</summary>
/// <param name="Key">Identificador estável da linha (para a caixinha).</param>
/// <param name="Current">O que está instalado agora ("560.94", "Sem driver"...), ou vazio quando não se sabe.</param>
/// <param name="New">A versão nova ou o nome do driver oferecido; vazio quando não há driver automático.</param>
/// <param name="UpdateIds">Ids do Windows Update a instalar (Source = WindowsUpdate).</param>
/// <param name="Page">Página oficial ou busca no Catálogo do Windows Update, quando não dá para instalar sozinho.</param>
public sealed record DriverItem(string Key, string CategoryId, string Device, string Current, string New, string Date,
    DriverItemKind Kind, DriverSource Source, IReadOnlyList<string> UpdateIds, string? Page, string Tip)
{
    public bool CanInstall => Source != DriverSource.None;
}

/// <summary>Situação de um item da roda.</summary>
public sealed record CategorySummary(DriverCategory Category, string Status, WheelState State, int Installed, IReadOnlyList<DriverItem> Items, string? Page = null);

public sealed record DriverScanResult(IReadOnlyList<CategorySummary> Categories, IReadOnlyList<DriverItem> Items, Motherboard? Board, bool UpdatesChecked)
{
    public int Installable => Items.Count(i => i.CanInstall);
}

/// <summary>
/// Verificação da tela Drivers e BIOS: junta o que está instalado, os aparelhos com problema, as atualizações do Windows Update,
/// a versão mais nova da NVIDIA e a BIOS, e organiza por tipo de peça. Só monta a lista; não instala nada.
/// </summary>
public static class DriverScan
{
    public const string Bios = "bios", Video = "video", Others = "outros";

    /// <summary>Os tipos, em ordem alfabética, com "Outros" no fim.</summary>
    public static IReadOnlyList<DriverCategory> Categories { get; } = new[]
    {
        new DriverCategory("armazenamento", "Armazenamento", ""),
        new DriverCategory("audio", "Áudio", ""),
        new DriverCategory(Bios, "BIOS", ""),
        new DriverCategory("bluetooth", "Bluetooth", ""),
        new DriverCategory("chipset", "Chipset e placa-mãe", ""),
        new DriverCategory(Video, "Placa de vídeo", ""),
        new DriverCategory("rede", "Rede (cabo)", ""),
        new DriverCategory("usb", "USB", ""),
        new DriverCategory("wifi", "Wi-Fi", ""),
        new DriverCategory(Others, "Outros", ""),
    };

    public static DriverCategory Category(string id) => Categories.FirstOrDefault(c => c.Id == id) ?? Categories[^1];

    /// <summary>Tipo de peça pela classe do Windows, nome do aparelho ou título do driver.</summary>
    public static string CategoryIdOf(string text) => DriverKinds.Of(text).Title switch
    {
        "Armazenamento" => "armazenamento",
        "Som" => "audio",
        "Bluetooth" => "bluetooth",
        "Chipset e sistema" => "chipset",
        "Vídeo" => Video,
        "Rede" => "rede",
        "USB" => "usb",
        "Wi-Fi" => "wifi",
        _ => Others,
    };

    /// <summary>
    /// ID de hardware para comparar: maiúsculas, sem espaços e sem a parte de revisão &amp;REV_xx (que muda sem trocar o driver).
    /// </summary>
    public static string NormalizeHardwareId(string id)
    {
        string t = id.Trim().ToUpperInvariant();
        int rev = t.IndexOf("&REV_", StringComparison.Ordinal);
        return rev >= 0 ? t[..rev] : t;
    }

    /// <summary>Drivers do Windows Update que servem para um aparelho (pelo ID de hardware).</summary>
    public static IReadOnlyList<PendingDriver> DriversForDevice(ProblemDevice device, IEnumerable<PendingDriver> pending)
    {
        var ids = device.HardwareIds.Select(NormalizeHardwareId).Where(x => x.Length > 0).ToHashSet();
        if (ids.Count == 0) return Array.Empty<PendingDriver>();
        return pending.Where(d => d.HardwareId.Length > 0 && ids.Contains(NormalizeHardwareId(d.HardwareId)))
            .GroupBy(d => d.Id).Select(g => g.First()).ToList();
    }

    /// <summary>Positivo se <paramref name="a"/> é mais nova que <paramref name="b"/> (formato da NVIDIA, 560.94).</summary>
    public static int CompareVersions(string a, string b)
    {
        bool okA = decimal.TryParse(a, NumberStyles.Number, CultureInfo.InvariantCulture, out var x);
        bool okB = decimal.TryParse(b, NumberStyles.Number, CultureInfo.InvariantCulture, out var y);
        return okA && okB ? x.CompareTo(y) : string.CompareOrdinal(a, b);
    }

    /// <summary>Página oficial de drivers de vídeo do fabricante.</summary>
    public static string OfficialPage(GpuVendor vendor) => vendor switch
    {
        GpuVendor.Nvidia => "https://www.nvidia.com/Download/index.aspx?lang=pt-br",
        GpuVendor.Amd => "https://www.amd.com/pt/support/download/drivers.html",
        GpuVendor.Intel => "https://www.intel.com.br/content/www/br/pt/support/detect.html",
        _ => "https://www.microsoft.com/pt-br/windows/",
    };

    /// <summary>Idade da BIOS em palavras: "menos de 1 ano", "1 ano", "3 anos".</summary>
    public static string Age(DateTime date, DateTime now)
    {
        int years = now.Year - date.Year - (now.DayOfYear < date.DayOfYear ? 1 : 0);
        return years <= 0 ? "menos de 1 ano" : years == 1 ? "1 ano" : $"{years} anos";
    }

    /// <summary>Linha da BIOS na roda (só informa: o MB não atualiza BIOS).</summary>
    public static (string Status, WheelState State) BiosStatus(Motherboard? board, DateTime now) => board switch
    {
        null => ("Não identificada", WheelState.Unverified),
        { BiosDate: { } d } => ($"De {d:yyyy} ({Age(d, now)})", WheelState.Ok),
        _ => (board.Bios.Length > 0 ? board.Bios : "Versão lida", WheelState.Ok),
    };

    /// <summary>Monta a lista e a situação de cada tipo. <paramref name="pending"/> nulo: não deu para consultar o Windows Update.</summary>
    public static DriverScanResult Build(IEnumerable<InstalledDriver> installed, IEnumerable<ProblemDevice> problems, IReadOnlyList<PendingDriver>? pending,
        IEnumerable<GpuDriverInfo> gpus, NvidiaLatest? nvidia, Motherboard? board, DateTime now)
    {
        var offers = pending ?? Array.Empty<PendingDriver>();
        var items = new List<DriverItem>();
        var used = new HashSet<string>();

        // aparelhos sem driver ou com defeito: o driver do Windows Update que casa com o ID de hardware, ou a busca no Catálogo
        foreach (var p in problems)
        {
            var match = DriversForDevice(p, offers);
            foreach (var m in match) used.Add(m.Id);
            string cat = CategoryIdOf(p.Class + " " + p.Name);
            string hw = p.HardwareIds.FirstOrDefault() ?? "";
            items.Add(new DriverItem("dev:" + p.DeviceId, cat, p.Name, p.Missing ? "Sem driver" : "Com defeito",
                match.Count > 0 ? match[0].Title : "", match.Count > 0 ? match[0].Date : "", DriverItemKind.Missing,
                match.Count > 0 ? DriverSource.WindowsUpdate : DriverSource.None, match.Select(m => m.Id).ToList(),
                match.Count > 0 || hw.Length == 0 ? null : DeviceDrivers.CatalogUrl(hw), p.Explanation));
        }

        // NVIDIA: versão mais nova direto do servidor da NVIDIA
        var gpuList = gpus.ToList();
        var nv = gpuList.FirstOrDefault(g => g.Vendor == GpuVendor.Nvidia);
        bool nvidiaItem = false;
        if (nv is not null && nvidia is not null && CompareVersions(nvidia.Version, nv.DisplayVersion) > 0)
        {
            nvidiaItem = true;
            items.Add(new DriverItem("nvidia", Video, nv.Name, nv.DisplayVersion, nvidia.Version, "", DriverItemKind.Update, DriverSource.Nvidia,
                Array.Empty<string>(), null, "Baixado do servidor oficial da NVIDIA, com a assinatura conferida."));
        }

        // as outras atualizações do Windows Update (o vídeo NVIDIA fica com o da NVIDIA, que é mais novo)
        foreach (var d in offers.Where(d => !used.Contains(d.Id)).GroupBy(d => d.Id).Select(g => g.First()))
        {
            string text = d.Title + " " + d.Model;
            string cat = CategoryIdOf(text);
            if (nvidiaItem && cat == Video && (text + " " + d.Manufacturer).Contains("nvidia", StringComparison.OrdinalIgnoreCase)) continue;
            string device = d.Model.Length > 0 ? d.Model : d.Title;
            items.Add(new DriverItem("wu:" + d.Id, cat, device, "", d.Title, d.Date, DriverItemKind.Update, DriverSource.WindowsUpdate,
                new[] { d.Id }, null, string.Join(" · ", new[] { d.Manufacturer, d.Model, d.HardwareId }.Where(x => !string.IsNullOrWhiteSpace(x)))));
        }

        var installedList = installed.ToList();
        var summaries = new List<CategorySummary>();
        foreach (var c in Categories)
        {
            if (c.Id == Bios)
            {
                var (status, state) = BiosStatus(board, now);
                summaries.Add(new CategorySummary(c, status, state, board is null ? 0 : 1, Array.Empty<DriverItem>(), board?.SupportUrl));
                continue;
            }
            var mine = items.Where(i => i.CategoryId == c.Id).OrderBy(i => i.Kind).ThenBy(i => i.Device, StringComparer.CurrentCultureIgnoreCase).ToList();
            int count = installedList.Count(d => CategoryIdOf(d.Class + " " + d.Device) == c.Id);
            string? page = c.Id == Video ? gpuList.Where(g => g.Vendor is GpuVendor.Amd or GpuVendor.Intel).Select(g => OfficialPage(g.Vendor)).FirstOrDefault() : null;
            int missing = mine.Count(i => i.Kind == DriverItemKind.Missing), updates = mine.Count - missing;
            var (text, st) = (missing, updates, count) switch
            {
                ( > 0, _, _) => (missing == 1 ? "1 sem driver" : $"{missing} sem driver", WheelState.Bad),
                (_, > 0, _) => (updates == 1 ? "1 atualização" : $"{updates} atualizações", WheelState.Attention),
                (_, _, 0) => ("Nenhum aparelho", WheelState.Unverified),
                _ when pending is null => ("Sem consulta ao Windows Update", WheelState.Unverified),
                _ => ("Tudo certo", WheelState.Ok),
            };
            summaries.Add(new CategorySummary(c, text, st, count, mine, page));
        }

        var ordered = summaries.SelectMany(s => s.Items).ToList();
        return new DriverScanResult(summaries, ordered, board, pending is not null);
    }

    /// <summary>Ordem da instalação: um grupo por item da roda, na ordem da roda; só o que dá para instalar.</summary>
    public static IReadOnlyList<(DriverCategory Category, IReadOnlyList<DriverItem> Items)> InstallPlan(IEnumerable<DriverItem> chosen)
    {
        var list = chosen.Where(i => i.CanInstall).ToList();
        return Categories.Select(c => (c, (IReadOnlyList<DriverItem>)list.Where(i => i.CategoryId == c.Id).ToList()))
            .Where(g => g.Item2.Count > 0).ToList();
    }

    /// <summary>Frase do resultado.</summary>
    public static string Summary(DriverScanResult r)
    {
        int missing = r.Items.Count(i => i.Kind == DriverItemKind.Missing), updates = r.Items.Count - missing;
        if (r.Items.Count == 0)
            return r.UpdatesChecked ? "Todos os drivers estão em dia." : "Nenhum aparelho com problema. Não deu para consultar o Windows Update agora.";
        var parts = new List<string>();
        if (missing > 0) parts.Add(missing == 1 ? "1 aparelho sem driver" : $"{missing} aparelhos sem driver");
        if (updates > 0) parts.Add(updates == 1 ? "1 atualização" : $"{updates} atualizações");
        string text = string.Join(" e ", parts) + ".";
        int manual = r.Items.Count(i => !i.CanInstall);
        return manual > 0 ? text + $" {manual} precisa(m) do site do fabricante." : text;
    }
}
