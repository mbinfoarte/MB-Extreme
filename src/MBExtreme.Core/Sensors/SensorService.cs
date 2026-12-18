using System.Runtime.Versioning;
using LibreHardwareMonitor.Hardware;

namespace MBExtreme.Core.Sensors;

/// <summary>Lê temperaturas, cargas, energia e ventoinhas pela biblioteca LibreHardwareMonitor. Requer administrador.</summary>
[SupportedOSPlatform("windows")]
public sealed class SensorService : IDisposable
{
    private readonly Computer? _computer;
    private readonly WindowsUsage _usage = new();
    private readonly string? _openError;

    public SensorService()
    {
        try
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = true,
                IsControllerEnabled = true,
                IsMemoryEnabled = true,   // temperatura dos pentes (sensor SPD), quando o pente tem
            };
            _computer.Open();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _openError = ex.Message;
            _computer = null;
        }
    }

    private static bool IsAdministrator { get; } = DetectAdmin();

    private static bool DetectAdmin()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { return false; }
    }

    private readonly object _readGate = new();

    /// <summary>Última leitura feita por qualquer tela, com a hora (UTC). O medidor de energia reaproveita para não ler duas vezes.</summary>
    public (SensorSnapshot Snapshot, DateTime AtUtc)? Last { get; private set; }

    /// <summary>Lê todos os sensores. Uma leitura por vez: a biblioteca não aceita duas atualizações ao mesmo tempo.</summary>
    public SensorSnapshot Read()
    {
        lock (_readGate)
        {
            var snapshot = ReadCore();
            Last = (snapshot, DateTime.UtcNow);
            return snapshot;
        }
    }

    private SensorSnapshot ReadCore()
    {
        if (_computer is null)
            return SensorSnapshot.Unavailable(_openError ?? "Sensores indisponíveis.");

        bool cpuFound = false;
        int cpuSensors = 0;
        double? cpuTemp = null, cpuLoad = null, cpuPower = null, cpuClock = null;
        double? gpuTemp = null, gpuLoad = null, gpuPower = null, gpuClock = null;
        var fans = new List<FanReading>();
        var cpuTemps = new List<(string Name, double Value)>();
        var gpus = new List<GpuReading>();
        string? cpuName = null;
        var coreLoads = new List<(string, double)>();
        var cpuVolts = new List<(string, double)>();
        var boardVolts = new List<(string, double)>();
        var memTemps = new List<(string, double)>();
        var gpuExtra = new Dictionary<string, (double? Volt, double? MemClock, double? Hotspot, double? Used, double? Total)>();

        try
        {
            foreach (var hardware in Flatten(_computer.Hardware))
            {
                hardware.Update();
                bool isCpu = hardware.HardwareType == HardwareType.Cpu;
                if (isCpu) { cpuFound = true; cpuSensors += hardware.Sensors.Count(x => x.SensorType == SensorType.Temperature && x.Value is float t && SensorRules.IsValidTemperature(t)); }
                bool isGpu = hardware.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;
                if (isCpu) cpuName ??= hardware.Name;
                foreach (var sensor in hardware.Sensors)
                {
                    if (sensor.Value is not float v) continue;
                    if (isCpu && sensor.SensorType == SensorType.Load) coreLoads.Add((sensor.Name, v));
                    if (isCpu && sensor.SensorType == SensorType.Voltage) cpuVolts.Add((sensor.Name, v));
                    if (hardware.HardwareType is HardwareType.SuperIO or HardwareType.Motherboard && sensor.SensorType == SensorType.Voltage) boardVolts.Add((sensor.Name, v));
                    if (hardware.HardwareType == HardwareType.Memory && sensor.SensorType == SensorType.Temperature && SensorRules.IsValidTemperature(v))
                        memTemps.Add((hardware.Name.Contains("DIMM", StringComparison.OrdinalIgnoreCase) || sensor.Name.Contains("DIMM", StringComparison.OrdinalIgnoreCase) ? sensor.Name : hardware.Name + " " + sensor.Name, v));
                }
                if (isGpu)
                {
                    double? volt = null, memClock = null, hot = null, used = null, total = null;
                    foreach (var sensor in hardware.Sensors)
                    {
                        if (sensor.Value is not float v) continue;
                        if (sensor.SensorType == SensorType.Voltage) volt ??= v is > 0.4f and < 2f ? v : null;
                        else if (sensor.SensorType == SensorType.Clock && sensor.Name.Contains("Memory", StringComparison.OrdinalIgnoreCase)) memClock = v;
                        else if (sensor.SensorType == SensorType.Temperature && sensor.Name.Contains("Hot", StringComparison.OrdinalIgnoreCase) && SensorRules.IsValidTemperature(v)) hot = v;
                        else if (sensor.SensorType == SensorType.SmallData && sensor.Name.Contains("Memory Used", StringComparison.OrdinalIgnoreCase)) used = v;
                        else if (sensor.SensorType == SensorType.SmallData && sensor.Name.Contains("Memory Total", StringComparison.OrdinalIgnoreCase)) total = v;
                    }
                    gpuExtra[hardware.Name] = (volt, memClock, hot, used, total);
                }

                foreach (var sensor in hardware.Sensors)
                {
                    if (sensor.Value is not float raw) continue;
                    double value = raw;
                    if (sensor.SensorType == SensorType.Temperature && !SensorRules.IsValidTemperature(value)) continue; // 0 °C é leitura quebrada, não temperatura
                    string name = sensor.Name;

                    if (sensor.SensorType == SensorType.Fan && value > 0)
                        fans.Add(new FanReading(name, value, isGpu));

                    if (isCpu)
                    {
                        switch (sensor.SensorType)
                        {
                            case SensorType.Temperature when IsPreferredCpuTemperature(name):
                                cpuTemp = Math.Max(cpuTemp ?? 0, value);
                                break;
                            case SensorType.Temperature:
                                cpuTemp ??= value;
                                break;
                            case SensorType.Load when name == "CPU Total":
                                cpuLoad = value;
                                break;
                            case SensorType.Power when name.Contains("Package", StringComparison.OrdinalIgnoreCase):
                                cpuPower = value;
                                break;
                            case SensorType.Clock when name.StartsWith("Core #", StringComparison.OrdinalIgnoreCase):
                                cpuClock = cpuClock is null ? value : (cpuClock + value) / 2;
                                break;
                        }
                    }
                }
                if (isCpu)
                    cpuTemps.AddRange(hardware.Sensors.Where(x => x.SensorType == SensorType.Temperature && x.Value is float t && SensorRules.IsValidTemperature(t))
                        .Select(x => (x.Name, (double)x.Value!.Value)));
                if (isGpu)
                {
                    // cada placa separada: com integrada + dedicada, a dedicada é a que aparece
                    double? t = null, l = null, p = null, c = null;
                    foreach (var sensor in hardware.Sensors)
                    {
                        if (sensor.Value is not float raw) continue;
                        double value = raw;
                        switch (sensor.SensorType)
                        {
                            case SensorType.Temperature when !SensorRules.IsValidTemperature(value): break;
                            case SensorType.Temperature when sensor.Name == "GPU Core": t = value; break;
                            case SensorType.Temperature: t ??= value; break;
                            case SensorType.Load when sensor.Name == "GPU Core": l = value; break;
                            case SensorType.Power: p ??= value; break;
                            case SensorType.Clock when sensor.Name == "GPU Core": c = value; break;
                        }
                    }
                    gpus.Add(new GpuReading(hardware.HardwareType.ToString(), hardware.Name, t, l, p, c));
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return SensorSnapshot.Unavailable("Falha ao ler os sensores: " + ex.Message);
        }

        if (UsageRules.CpuTemperature(cpuTemps) is { } bestCpu) cpuTemp = bestCpu;
        if (UsageRules.PickGpu(gpus) is { } gpu) (gpuTemp, gpuLoad, gpuPower, gpuClock) = (gpu.Temperature, gpu.Load, gpu.Power, gpu.Clock);
        // uso igual ao do Gerenciador de Tarefas (contadores do Windows); a biblioteca fica de reserva
        if (_usage.Cpu() is { } windowsCpu) cpuLoad = windowsCpu;
        if (_usage.Gpu() is { } windowsGpu) gpuLoad = windowsGpu;

        string? message = null;
        if (cpuTemp is null)
        {
            // leitura reserva: zona térmica do Windows (aproximada, mas não precisa de driver)
            cpuTemp = ThermalZone.Read();
            message = cpuTemp is null
                ? SensorRules.WhyCpuTemperatureIsMissing(IsAdministrator, _openError, cpuFound, cpuSensors)
                : "Temperatura aproximada (zona térmica do Windows); para a leitura exata do núcleo, rode como administrador e instale o PawnIO.";
        }
        var picked = UsageRules.PickGpu(gpus);
        var extra = picked is not null && gpuExtra.TryGetValue(picked.Name, out var e) ? e : default;
        var detail = new SensorDetail(cpuName, SensorPick.CoreLoads(coreLoads), SensorPick.CpuVoltage(cpuVolts, boardVolts),
            picked?.Name, extra.Volt, extra.MemClock, extra.Hotspot, extra.Used, extra.Total, memTemps);
        return new SensorSnapshot(true, message, cpuTemp, cpuLoad, cpuPower, cpuClock,
            gpuTemp, gpuLoad, gpuPower, gpuClock, fans) { Detail = detail };
    }

    /// <summary>Texto para o suporte: administrador, o que a biblioteca enxergou e cada sensor com valor.</summary>
    public string Diagnose()
    {
        var text = new System.Text.StringBuilder();
        text.AppendLine($"Administrador: {(IsAdministrator ? "sim" : "não")}");
        text.AppendLine($"Sistema: {Environment.OSVersion.VersionString}");
        if (_openError is not null) text.AppendLine("Erro ao abrir: " + _openError);
        if (_computer is null) return text.ToString();
        try
        {
            foreach (var hardware in Flatten(_computer.Hardware))
            {
                hardware.Update();
                text.AppendLine($"\n[{hardware.HardwareType}] {hardware.Name} ({hardware.Sensors.Length} sensores)");
                foreach (var sensor in hardware.Sensors)
                    text.AppendLine($"  {sensor.SensorType,-12} {sensor.Name,-28} {(sensor.Value is float v ? v.ToString("0.##") : "sem valor")}");
            }
            text.AppendLine($"\nZona térmica do Windows: {(ThermalZone.Read() is { } z ? z + " °C" : "indisponível")}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { text.AppendLine("Falha na leitura: " + ex.Message); }
        return text.ToString();
    }

    private static bool IsPreferredCpuTemperature(string name) =>
        name.Contains("Package", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Tdie", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Average", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<IHardware> Flatten(IEnumerable<IHardware> hardware)
    {
        foreach (var item in hardware)
        {
            yield return item;
            foreach (var child in Flatten(item.SubHardware))
                yield return child;
        }
    }

    public void Dispose()
    {
        _usage.Dispose();
        _computer?.Close();
    }
}
