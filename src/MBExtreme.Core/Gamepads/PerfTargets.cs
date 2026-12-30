using System.Runtime.Versioning;
using Microsoft.Win32;
using MBExtreme.Core.Hardware;

namespace MBExtreme.Core.Gamepads;

/// <summary>Onde o Desempenho e latência é aplicado.</summary>
[Flags]
public enum PerfTarget { None = 0, Pad = 1, Mouse = 2, Keyboard = 4, Gpu = 8, Usb = 16 }

/// <summary>Quais ajustes do Windows entram para cada aparelho escolhido, em cada nível. Tudo tem volta na Central Desfazer.</summary>
public static class PerfPlan
{
    public const string MousePower = "perf-mouse-power", KeyboardPower = "perf-keyboard-power", UsbRestPower = "perf-usb-power";

    /// <summary>Ajustes gerais que já existiam fora desta tela: o Desfazer daqui não mexe neles.</summary>
    private static readonly string[] General = { "power-usb-suspend", "power-pcie-aspm", "game-mmcss", "game-sysresponsiveness", "game-msi-mode" };

    public static IReadOnlyList<string> TweakIds(PerfTarget targets, CompetitiveLevel level)
    {
        var ids = new List<string>();
        if (targets == PerfTarget.None) return ids;
        bool usb = (targets & ~PerfTarget.Gpu) != 0;
        if (usb) ids.Add("power-usb-suspend");
        // os hubs ficam no caminho de todo aparelho USB: entram com qualquer um deles
        if (usb) ids.Add(PadCompetitive.UsbPower);
        if (targets.HasFlag(PerfTarget.Pad)) ids.Add(PadCompetitive.BluetoothPower);
        if (targets.HasFlag(PerfTarget.Mouse)) ids.Add(MousePower);
        if (targets.HasFlag(PerfTarget.Keyboard)) ids.Add(KeyboardPower);
        if (targets.HasFlag(PerfTarget.Usb)) ids.Add(UsbRestPower);
        if (targets.HasFlag(PerfTarget.Gpu)) ids.Add("power-pcie-aspm");
        if (level >= CompetitiveLevel.Avancado)
        {
            if (targets.HasFlag(PerfTarget.Pad)) ids.Add(PadCompetitive.InternalBluetoothOff);
            ids.AddRange(new[] { "game-mmcss", "game-sysresponsiveness" });
        }
        if (level >= CompetitiveLevel.Extreme)
        {
            if (usb) ids.Add(PadCompetitive.UsbMsi);
            if (targets.HasFlag(PerfTarget.Gpu)) ids.Add("game-msi-mode");
        }
        return ids;
    }

    /// <summary>O que o botão Desfazer desta tela tira.</summary>
    public static IReadOnlyList<string> UndoIds { get; } =
        TweakIds(PerfTarget.Pad | PerfTarget.Mouse | PerfTarget.Keyboard | PerfTarget.Gpu | PerfTarget.Usb, CompetitiveLevel.Extreme).Except(General).ToList();

    /// <summary>Aparelho que está numa porta → o que marcar em "Onde aplicar".</summary>
    public static PerfTarget TargetOf(UsbUse use) => use switch
    {
        UsbUse.Controller or UsbUse.BluetoothAdapter => PerfTarget.Pad,
        UsbUse.Mouse => PerfTarget.Mouse,
        UsbUse.Keyboard => PerfTarget.Keyboard,
        UsbUse.None => PerfTarget.None,
        _ => PerfTarget.Usb,
    };

    /// <summary>"VID_046D&amp;PID_C08B" a partir do endereço do aparelho no Windows. Null = não é USB.</summary>
    public static string? HardwareId(string? instanceId)
    {
        string id = (instanceId ?? "").ToUpperInvariant();
        int vid = id.IndexOf("VID_", StringComparison.Ordinal);
        if (vid < 0 || id.Length < vid + 17 || string.CompareOrdinal(id, vid + 8, "&PID_", 0, 5) != 0) return null;
        return id.Substring(vid, 17);
    }

    /// <summary>Nota de um tempo de resposta: 0 = ótimo, 1 = dá para melhorar, 2 = lento.</summary>
    public static int Grade(double ms) => ms <= 2.1 ? 0 : ms <= 5 ? 1 : 2;

    /// <summary>
    /// Resposta do teclado pelos instantes (ms) das teclas batidas em sequência: o menor intervalo que se repete é o passo com que ele manda
    /// as teclas. É um teto ("até X ms"): quem bate devagar vê um número maior, nunca menor. Null = poucas teclas.
    /// </summary>
    public static double? KeyboardMs(IReadOnlyList<double> timesMs)
    {
        var gaps = new List<double>();
        for (int i = 1; i < timesMs.Count; i++)
        {
            double g = timesMs[i] - timesMs[i - 1];
            if (g is >= 0.8 and < 60) gaps.Add(g);   // abaixo disso são teclas que vieram no mesmo pacote
        }
        if (gaps.Count < 25) return null;
        gaps.Sort();
        return Math.Round(gaps[gaps.Count / 20], 1);
    }
}

/// <summary>Aparelhos USB ligados agora, separados pelo uso, para os ajustes de energia por aparelho.</summary>
[SupportedOSPlatform("windows")]
public static class PerfUsb
{
    private static readonly object Gate = new();
    private static (DateTime At, IReadOnlyList<UsbPortInfo> Ports) _cache = (DateTime.MinValue, Array.Empty<UsbPortInfo>());

    /// <summary>Portas lidas há pouco (a leitura leva alguns décimos e vários ajustes perguntam em seguida).</summary>
    private static IReadOnlyList<UsbPortInfo> Ports()
    {
        lock (Gate)
        {
            if ((DateTime.UtcNow - _cache.At).TotalSeconds < 5) return _cache.Ports;
            IReadOnlyList<UsbPortInfo> ports;
            try { ports = WinUsbTopology.Read(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException or IOException) { ports = Array.Empty<UsbPortInfo>(); }
            _cache = (DateTime.UtcNow, ports);
            return ports;
        }
    }

    /// <summary>Filtro para os ajustes de energia: só os aparelhos ligados agora cujo uso é aceito.</summary>
    public static Func<string, RegistryKey, bool> Connected(Func<UsbUse, bool> use)
    {
        var ids = Ports().Where(p => use(p.Use)).Select(p => PerfPlan.HardwareId(p.InstanceId)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (device, _) => PerfPlan.HardwareId(device) is { } id && ids.Contains(id);
    }

    /// <summary>O que sobra: nem hub, controle, Bluetooth, mouse ou teclado (cada um deles tem o próprio ajuste).</summary>
    public static bool IsRest(UsbUse use) => PerfPlan.TargetOf(use) == PerfTarget.Usb && use != UsbUse.Hub;
}
