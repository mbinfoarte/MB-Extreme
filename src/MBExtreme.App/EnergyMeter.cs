using System.Runtime.InteropServices;
using System.Windows.Threading;
using MBExtreme.Core.Energy;

namespace MBExtreme.UI;

/// <summary>
/// Soma o consumo do PC enquanto o programa está aberto (inclusive na bandeja): uma leitura por minuto do processador e da placa de
/// vídeo, guardada por dia em energia.json. Só lê, não muda nada no PC.
/// </summary>
internal sealed class EnergyMeter
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);
    private readonly DispatcherTimer _timer = new() { Interval = Every };
    private bool _started, _reading;
    private int _ticks;

    public EnergyLedger Ledger { get; } = EnergyLedger.Load();

    /// <summary>Notebook gasta bem menos com o resto do PC: muda a estimativa.</summary>
    public EnergyModel Model { get; } = HasBattery() ? EnergyModel.Notebook : EnergyModel.Desktop;

    /// <summary>Avisa as telas abertas quando uma leitura nova entrou.</summary>
    public event EventHandler? Changed;

    public EnergyMeter() => _timer.Tick += async (_, _) => await TickAsync();

    public void Start()
    {
        if (_started) return;
        _started = true;
        try
        {
            double awake = AwakeSeconds();
            var boot = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
            Ledger.CatchUp(DateTime.Now, boot, awake);
            Ledger.Save();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        _timer.Start();
    }

    public void Shutdown()
    {
        _timer.Stop();
        if (_started) Ledger.Save();
    }

    public EnergyReport Report(EnergyPeriod period) =>
        EnergyReporter.Build(Ledger.Data, period, Model, DateOnly.FromDateTime(DateTime.Now));

    public void SetTariff(double perKwh)
    {
        if (!(perKwh > 0 && perKwh < 50)) return;
        Ledger.Data.TariffPerKwh = perKwh;
        Ledger.Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task TickAsync()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            var sensors = await AppServices.Sensors;
            // reaproveita a leitura do Painel ou do overlay quando é recente; senão lê em segundo plano
            var last = sensors.Last;
            var snap = last is { } l && DateTime.UtcNow - l.AtUtc < TimeSpan.FromSeconds(10)
                ? l.Snapshot
                : await Task.Run(sensors.Read);
            double? cpu = snap.Available ? snap.CpuPowerWatts : null;
            double? gpu = snap.Available ? snap.GpuPowerWatts : null;
            Ledger.AddMeasured(DateTime.Now, AwakeSeconds(), cpu, gpu);
            if (++_ticks % 10 == 0) Ledger.Save();   // grava a cada 10 minutos (e ao fechar)
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        finally { _reading = false; }
    }

    // tempo acordado do Windows desde o boot, sem contar suspensão e hibernação
    [DllImport("kernel32.dll")]
    private static extern bool QueryUnbiasedInterruptTime(out ulong unbiasedTime);

    private static double AwakeSeconds() =>
        QueryUnbiasedInterruptTime(out var t) ? t / 10_000_000.0 : Environment.TickCount64 / 1000.0;

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    private static bool HasBattery()
    {
        try { return GetSystemPowerStatus(out var s) && s.BatteryFlag != 128 && s.BatteryFlag != 255; }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }
}
