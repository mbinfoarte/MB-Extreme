using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MBExtreme.Core.Hardware;
using MBExtreme.Core.Tweaks;
using MBExtreme.Core.Windows;
using Microsoft.Win32;

namespace MBExtreme.Core.Gamepads;

/// <summary>Níveis do Controle competitivo (modo futebol e corrida).</summary>
public enum CompetitiveLevel { Basico, Avancado, Extreme }

/// <summary>
/// O que cada nível do Controle competitivo liga. Tudo é ajuste da Central Desfazer (tem volta) ou opção do próprio programa.
/// </summary>
public static class PadCompetitive
{
    public const string UsbPower = "pad-usb-power", BluetoothPower = "pad-bt-power", InternalBluetoothOff = "pad-bt-internal-off", UsbMsi = "pad-usb-msi";

    /// <summary>Ajustes do Windows do nível (cada nível inclui os de baixo).</summary>
    public static IReadOnlyList<string> TweakIds(CompetitiveLevel level)
    {
        var ids = new List<string> { "power-usb-suspend", UsbPower, BluetoothPower };
        if (level >= CompetitiveLevel.Avancado) ids.AddRange(new[] { InternalBluetoothOff, "game-mmcss", "game-sysresponsiveness" });
        if (level >= CompetitiveLevel.Extreme) ids.Add(UsbMsi);
        return ids;
    }

    /// <summary>Opções do próprio programa: leitura direta (Avançado) e prioridade máxima com relógio de 1 ms (Extreme).</summary>
    public static (bool DirectRead, bool HighPriority) ProgramOptions(CompetitiveLevel level) =>
        (level >= CompetitiveLevel.Avancado, level >= CompetitiveLevel.Extreme);

    /// <summary>O que aparece em cada cartão de nível.</summary>
    public static IReadOnlyList<string> Items(CompetitiveLevel level) => level switch
    {
        CompetitiveLevel.Basico => new[]
        {
            "USB, hubs e controle sem economia de energia", "Adaptador Bluetooth sem economia de energia", "Avisos de fone Bluetooth e Wi-Fi em 2,4 GHz",
        },
        CompetitiveLevel.Avancado => new[]
        {
            "Tudo do Básico", "Desliga o Bluetooth interno quando há adaptador USB", "Prioridade de jogos no agendador do Windows",
            "Leitura direta do controle no programa", "Dicas no jogo: V-Sync, fps, Reflex/Anti-Lag e modo jogo da TV",
        },
        _ => new[] { "Tudo do Avançado", "Modo MSI nos controladores USB", "Prioridade máxima e relógio de 1 ms na leitura do controle", "Overclock 1000 Hz (se ativado na aba dele)" },
    };

    /// <summary>Dicas de configuração dentro do jogo (o que mais reduz atraso em futebol e corrida a 60 fps).</summary>
    public static IReadOnlyList<string> GameTips { get; } = new[]
    {
        "V-Sync desligado no jogo; use o G-Sync/FreeSync do monitor se tiver.",
        "Limite de fps alto (ou o dobro da taxa da TV) em vez de 60 fixo.",
        "NVIDIA Reflex ou AMD Anti-Lag ligado quando o jogo oferecer.",
        "Na TV: modo Jogo (ALLM) ligado e processamento de imagem desligado.",
    };
}

/// <summary>Estado do overclock pelo que foi medido e instalado.</summary>
public enum OverclockState { NotSupported, DriverMissing, NotActive, Partial, Active }

/// <summary>
/// Overclock da taxa do DualSense (PS5) e do DualShock 4 (PS4) no cabo, de 250 Hz para 1000 Hz, pelo driver hidusbf (gratuito, do autor
/// LordOfMice). As versões atuais são assinadas pela Microsoft: funcionam com o Secure Boot ligado e sem modo de teste. A taxa é escolhida
/// na janela do próprio driver (o programa mostra qual linha é o controle) e confirmada pela medição.
/// </summary>
public static class PadOverclock
{
    public const string RepositoryUrl = "https://github.com/LordOfMice/hidusbf";
    public const string DownloadUrl = "https://github.com/LordOfMice/hidusbf/raw/master/hidusbf.zip";
    public const int TargetHz = 1000;

    /// <summary>Só estes controles: DualShock 4 (as duas versões) e DualSense. Nenhum outro.</summary>
    public static bool IsSupported(ushort vendor, ushort product) => vendor == 0x054C && product is 0x05C4 or 0x09CC or 0x0CE6;

    public static string ModelName(ushort product) => product == 0x0CE6 ? "DualSense (PS5)" : "DualShock 4 (PS4)";

    /// <summary>Texto da linha do controle na janela do hidusbf, para a pessoa achar.</summary>
    public static string SetupLine(ushort product) => $"VID_054C&PID_{product:X4} ({(product == 0x0CE6 ? "Wireless Controller / DualSense" : "Wireless Controller")})";

    public static OverclockState StateFrom(bool supported, bool driverInstalled, double? measuredHz)
    {
        if (!supported) return OverclockState.NotSupported;
        if (!driverInstalled) return OverclockState.DriverMissing;
        if (measuredHz is null || measuredHz < 400) return OverclockState.NotActive;
        return measuredHz >= 800 ? OverclockState.Active : OverclockState.Partial;
    }

    public static string StateText(OverclockState state, double? measuredHz) => state switch
    {
        OverclockState.NotSupported => "Só o DualSense e o DualShock 4 no cabo USB.",
        OverclockState.DriverMissing => "Driver ainda não instalado.",
        OverclockState.NotActive => measuredHz is { } hz ? $"Medido: {hz:0} Hz. Escolha 1000 na janela do driver e meça de novo." : "Meça para conferir a taxa atual.",
        OverclockState.Partial => $"Medido: {measuredHz:0} Hz. Confira se escolheu 1000 e se o controle está direto numa porta traseira.",
        _ => $"Ativo: {measuredHz:0} Hz (um comando a cada {1000 / measuredHz!.Value:0.0} ms).",
    };

    /// <summary>Avisos antes de ativar: o que verificar e o que pode dar problema.</summary>
    public static IReadOnlyList<(bool Ok, string Text)> Checks(bool driverInstalled, bool memoryIntegrityOn, bool usbConnected)
    {
        return new List<(bool, string)>
        {
            (usbConnected, usbConnected ? "Controle ligado no cabo USB." : "Ligue o controle no cabo USB (no Bluetooth a taxa não muda)."),
            (true, "Driver assinado pela Microsoft: o Secure Boot continua ligado, sem modo de teste."),
            (true, memoryIntegrityOn ? "Integridade de memória ligada: use a versão sem patch, que funciona com ela." : "Integridade de memória desligada."),
            (driverInstalled, driverInstalled ? "Driver hidusbf instalado." : "Driver ainda não instalado: o programa baixa do repositório oficial do autor."),
            (false, "Anti-cheat: é um driver de filtro de terceiros. Depois de ativar, abra seus jogos uma vez para conferir."),
        };
    }
}

/// <summary>Um item da conferência do overclock: situação, o que foi visto e o que fazer.</summary>
public sealed record OverclockCheck(bool? Ok, string Text, string? Next = null);

/// <summary>
/// Conferência passo a passo do overclock 1000 Hz, do mais básico ao final: cabo, driver instalado, driver rodando, filtro no controle,
/// Integridade de memória e a taxa medida. Mostra o primeiro passo que falta, para a pessoa saber exatamente o que fazer.
/// </summary>
public static class OverclockDiagnosis
{
    public static IReadOnlyList<OverclockCheck> Run(bool usb, bool driverInstalled, bool serviceRunning, bool filterOnPad, bool memoryIntegrityOn, double? measuredHz)
    {
        var list = new List<OverclockCheck>
        {
            usb ? new(true, "Controle no cabo USB.") : new(false, "Controle fora do cabo.", "Ligue o DualSense no cabo, direto numa porta de trás do PC. No Bluetooth a taxa não muda."),
            driverInstalled ? new(true, "Driver hidusbf instalado.") : new(false, "Driver hidusbf não instalado.", "Clique em \"Instalar driver e abrir a janela\" e, na janela, em Install Service."),
        };
        if (driverInstalled && !serviceRunning && filterOnPad)
            list.Add(new(false, "O controle está com o filtro, mas o driver não carregou: por isso ele fica apagado.",
                "Clique em \"Consertar o controle apagado\". Na janela do driver: clique em [with Problem], escolha a linha do controle, desmarque Filter On Device e clique em Restart. O controle volta na hora."));
        else if (driverInstalled)
            list.Add(serviceRunning ? new(true, "Driver rodando.")
                : new(false, "O driver está instalado, mas não está rodando.", memoryIntegrityOn
                    ? "A Integridade de memória pode estar bloqueando o driver. Use a versão sem patch (o programa já prepara) ou desligue em Segurança do Windows › Segurança do dispositivo › Isolamento de núcleo e reinicie o PC."
                    : "Reinicie o PC ou, na janela do driver, clique em Install Service de novo."));
        list.Add(filterOnPad ? new(true, "Filtro ligado no controle (Filter? = Yes).")
            : new(false, "Filtro ainda não está no controle.", "Na janela do driver: clique em [All], desmarque \"Mice Only\", escolha a linha VID_054C&PID_0CE6, marque Filter On Device, escolha 1000 e clique em Restart."));
        list.Add(new(memoryIntegrityOn ? null : true, memoryIntegrityOn ? "Integridade de memória ligada: a versão com patch não carrega; a sem patch, sim." : "Integridade de memória desligada."));
        list.Add(measuredHz switch
        {
            null => new(null, "Taxa ainda não medida.", "Clique em \"Reiniciar o controle e medir\"."),
            >= 800 => new(true, $"Medido: {measuredHz:0} Hz. Overclock ativo."),
            >= 400 => new(null, $"Medido: {measuredHz:0} Hz.", "Escolha 1000 na janela do driver e confira se o controle está direto numa porta de trás, sem hub."),
            _ => new(false, $"Medido: {measuredHz:0} Hz (taxa de fábrica).", "Depois de mudar na janela do driver, clique em \"Reiniciar o controle e medir\"."),
        });
        return list;
    }

    /// <summary>
    /// Cópias que trocam o driver com patch pelo sem patch, como o nopatch.cmd do autor: cada DRIVER\&lt;arquitetura&gt;\NOPATCH\hidusbf.sys
    /// vai para DRIVER\&lt;arquitetura&gt;\hidusbf.sys, que é o arquivo que o Setup.exe instala. O DualSense e o DualShock 4 são "Full Speed":
    /// o autor diz que esses nunca precisam do patch, e a versão sem patch é a única que carrega com a Integridade de memória ligada.
    /// </summary>
    public static IReadOnlyList<(string From, string To)> NoPatchCopies(IEnumerable<string> files)
    {
        var arch = new[] { "AMD64", "AMD64_AS", "NTX86", "NTX86_AS" };
        var list = new List<(string, string)>();
        foreach (string file in files)
        {
            var parts = file.Replace('\\', '/').Split('/');
            if (parts.Length < 3) continue;
            if (!parts[^1].Equals("hidusbf.sys", StringComparison.OrdinalIgnoreCase)) continue;
            if (!parts[^2].Equals("NOPATCH", StringComparison.OrdinalIgnoreCase)) continue;
            if (!arch.Contains(parts[^3], StringComparer.OrdinalIgnoreCase)) continue;
            var sep = file.Contains('\\') ? '\\' : '/';
            string archDir = file[..file.Replace('\\', '/').LastIndexOf("/" + parts[^2] + "/", StringComparison.Ordinal)];
            list.Add((file, archDir + sep + "hidusbf.sys"));
        }
        return list;
    }

    /// <summary>O primeiro passo que falta (null = tudo certo).</summary>
    public static OverclockCheck? NextStep(IReadOnlyList<OverclockCheck> checks) => checks.FirstOrDefault(c => c.Ok == false && c.Next is not null);

    /// <summary>
    /// Pasta com o driver sem patch para Windows 8.1 e acima (DRIVER\AMD64_AS\NOPATCH): o autor indica essa versão para controles e mouses
    /// "Full Speed" e ela foi refeita para funcionar com a Integridade de memória. Null se o pacote não tiver.
    /// </summary>
    public static string? NoPatchFolder(IEnumerable<string> folders)
    {
        static string Norm(string p) => p.Replace('\\', '/').TrimEnd('/');
        var list = folders.Select(Norm).ToList();
        return list.FirstOrDefault(f => f.EndsWith("/AMD64_AS/NOPATCH", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(f => f.EndsWith("/AMD64/NOPATCH", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Leituras do Windows para o Controle competitivo e o Overclock.</summary>
[SupportedOSPlatform("windows")]
public static class PadSystem
{
    /// <summary>O serviço do hidusbf existe (o driver foi instalado).</summary>
    public static bool OverclockDriverInstalled()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\hidusbf", false);
        return key is not null;
    }

    /// <summary>O serviço do hidusbf está rodando (carregado pelo Windows).</summary>
    public static bool OverclockServiceRunning()
    {
        // driver de filtro: só aparece rodando com o controle ligado no cabo
        try { return Shell.Run("sc.exe", "query", "hidusbf").Output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Instâncias do controle no USB (o aparelho e as interfaces dele), como o Windows guarda em Enum\USB.</summary>
    public static IReadOnlyList<string> PadInstances(ushort product)
    {
        var list = new List<string>();
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var usb = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB", false);
        if (usb is null) return list;
        string prefix = $"VID_054C&PID_{product:X4}";
        foreach (string dev in usb.GetSubKeyNames().Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            using var key = usb.OpenSubKey(dev, false);
            if (key is null) continue;
            foreach (string inst in key.GetSubKeyNames()) list.Add($@"USB\{dev}\{inst}");
        }
        return list;
    }

    /// <summary>O filtro hidusbf está ligado em alguma instância do controle (o "Filter? = Yes" da janela do driver).</summary>
    public static bool OverclockFilterOn(ushort product)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        foreach (string id in PadInstances(product))
        {
            using var key = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id, false);
            foreach (string name in new[] { "UpperFilters", "LowerFilters" })
                if (key?.GetValue(name) is string[] filters && filters.Any(f => f.Equals("hidusbf", StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    /// <summary>Desliga e liga o controle no Windows (o mesmo que tirar e pôr o cabo): o driver aplica a taxa nova.</summary>
    public static bool RestartPad(ushort product)
    {
        var parent = PadInstances(product).Where(id => !id.Contains("&MI_", StringComparison.OrdinalIgnoreCase)).ToList();
        bool any = false;
        foreach (string id in parent)
        {
            if (IsDisabled(id) is null) continue;   // instância antiga, de outra vez que o controle foi ligado
            var r = Shell.Run("pnputil.exe", "/restart-device", id);
            if (r.ExitCode != 0)
            {
                try { SetEnabled(id, false); SetEnabled(id, true); }
                catch (InvalidOperationException) { continue; }
            }
            any = true;
        }
        return any;
    }

    public static bool MemoryIntegrityOn()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", false);
        return key?.GetValue("Enabled") is int n && n == 1;
    }

    /// <summary>Fones e caixas de som Bluetooth ligados agora (um aparelho conta uma vez, mesmo com microfone).</summary>
    public static int BluetoothAudioDevices()
    {
        try
        {
            var enumeratorKey = new NAudio.CoreAudioApi.PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 24);
            var interfaceName = new NAudio.CoreAudioApi.PropertyKey(new Guid("026e516e-b814-414b-83cd-856d6fef4822"), 2);
            using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in devices.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.All, NAudio.CoreAudioApi.DeviceState.Active))
            {
                using (d)
                {
                    var props = d.Properties;
                    if (!props.Contains(enumeratorKey) || props[enumeratorKey].Value is not string enumerator) continue;
                    if (!enumerator.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)) continue;
                    names.Add(props.Contains(interfaceName) && props[interfaceName].Value is string n ? n : d.FriendlyName);
                }
            }
            return names.Count;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException) { return 0; }
    }

    public static bool WifiOn24GHz()
    {
        var wifi = MBExtreme.Core.Network.WifiService.Read();
        return wifi is { Connected: true } && (wifi.Band.Contains("2,4") || wifi.Band.Contains("2.4") || wifi.Channel is > 0 and <= 14);
    }

    /// <summary>Instâncias dos adaptadores Bluetooth internos (na placa-mãe ou na placa Wi-Fi) quando também há um adaptador USB ligado.</summary>
    public static IReadOnlyList<string> InternalRadiosWhenDongle(IReadOnlyList<UsbPortInfo> ports)
    {
        var bt = ports.Where(p => p.Use == UsbUse.BluetoothAdapter && p.InstanceId is not null).ToList();
        if (!bt.Any(p => p.Panel != UsbPanel.Internal)) return Array.Empty<string>();
        return bt.Where(p => p.Panel == UsbPanel.Internal).Select(p => p.InstanceId!).ToList();
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out int devInst, string id, int flags);
    [DllImport("cfgmgr32.dll")] private static extern int CM_Get_DevNode_Status(out int status, out int problem, int devInst, int flags);

    /// <summary>true = desativado no Gerenciador de Dispositivos; null = não encontrado.</summary>
    public static bool? IsDisabled(string instanceId)
    {
        try
        {
            if (CM_Locate_DevNodeW(out int inst, instanceId, 0) != 0) return null;
            if (CM_Get_DevNode_Status(out _, out int problem, inst, 0) != 0) return null;
            return problem == 22; // CM_PROB_DISABLED
        }
        catch (DllNotFoundException) { return null; }
    }

    public static void SetEnabled(string instanceId, bool enabled)
    {
        var result = Shell.Run("pnputil.exe", enabled ? "/enable-device" : "/disable-device", instanceId);
        if (result.ExitCode != 0) throw new InvalidOperationException((result.Output + " " + result.Error).Trim());
    }
}

/// <summary>Desativa aparelhos (ex.: o Bluetooth interno) e guarda quais foram, para religar no Desfazer.</summary>
[SupportedOSPlatform("windows")]
public sealed class DisableDevicesTweak : Tweak
{
    private readonly Func<IReadOnlyList<string>> _targets;

    public DisableDevicesTweak(TweakStore store, string id, TweakCategory category, TweakRisk risk, string title, string description, Func<IReadOnlyList<string>> targets)
        : base(store, id, category, risk, title, description) => _targets = targets;

    private string Prefix => Id + "|dev|";

    private IReadOnlyList<string> Saved() => Store.KeysWithPrefix(Prefix).Select(k => k[Prefix.Length..]).ToList();

    private IReadOnlyList<string> SafeTargets()
    {
        try { return _targets(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    public override bool? IsApplied()
    {
        var saved = Saved();
        if (saved.Count > 0) return saved.All(s => PadSystem.IsDisabled(s) != false);
        return SafeTargets().Count == 0 ? null : false;
    }

    public override void Apply()
    {
        var targets = SafeTargets();
        if (targets.Count == 0) throw new InvalidOperationException("Não há Bluetooth interno para desligar (é preciso ter também um adaptador Bluetooth USB ligado).");
        foreach (string id in targets)
        {
            PadSystem.SetEnabled(id, false);
            Store.Set(Prefix + id, "1");
        }
    }

    public override void Revert()
    {
        foreach (string id in Saved())
        {
            try { PadSystem.SetEnabled(id, true); }
            catch (InvalidOperationException) { /* aparelho removido: nada a religar */ }
            Store.Remove(Prefix + id);
        }
    }
}
