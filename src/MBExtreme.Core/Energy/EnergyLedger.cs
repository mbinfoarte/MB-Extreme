using System.Globalization;
using System.Text.Json;

namespace MBExtreme.Core.Energy;

/// <summary>Um dia do histórico de energia. Guarda só o que foi medido; o resto do PC e as horas sem medição são calculados no relatório.</summary>
public sealed class EnergyDay
{
    /// <summary>Data local no formato aaaa-mm-dd.</summary>
    public string Date { get; set; } = "";

    /// <summary>Energia do processador medida pelo sensor, em watt-hora.</summary>
    public double CpuWh { get; set; }

    /// <summary>Energia da placa de vídeo medida pelo sensor, em watt-hora.</summary>
    public double GpuWh { get; set; }

    /// <summary>Minutos com o programa aberto e o sensor respondendo.</summary>
    public double MeasuredMinutes { get; set; }

    /// <summary>Minutos com o PC ligado sem medição: programa fechado ou sensor sem leitura de energia.</summary>
    public double UnmeasuredMinutes { get; set; }
}

/// <summary>Arquivo do histórico de energia (%AppData%\MBExtreme\energia.json).</summary>
public sealed class EnergyData
{
    public List<EnergyDay> Days { get; set; } = new();

    /// <summary>Preço do kWh em reais, digitado pela pessoa (vem na conta de luz).</summary>
    public double TariffPerKwh { get; set; } = EnergyLedger.DefaultTariff;

    /// <summary>Início da sessão do Windows já contada (hora local do boot, arredondada ao minuto).</summary>
    public DateTime? BootKey { get; set; }

    /// <summary>Tempo acordado do Windows (sem contar suspensão) já contado nesta sessão, em segundos.</summary>
    public double AwakeCoveredSeconds { get; set; }
}

/// <summary>
/// Soma o consumo do PC dia a dia. O programa chama <see cref="AddMeasured"/> a cada leitura e <see cref="CatchUp"/> ao abrir,
/// para contar como "sem medição" o tempo em que o PC ficou ligado com o programa fechado.
/// </summary>
public sealed class EnergyLedger
{
    public const double DefaultTariff = 0.90;
    public const int KeepDays = 400;

    /// <summary>Um intervalo maior que isso entre duas leituras não é somado (o PC suspendeu ou o programa travou).</summary>
    public static readonly TimeSpan MaxSampleGap = TimeSpan.FromMinutes(3);

    private readonly string? _path;

    public EnergyData Data { get; private set; }

    public EnergyLedger(string? path = null, EnergyData? data = null)
    {
        _path = path;
        Data = data ?? new EnergyData();
    }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MBExtreme", "energia.json");

    public static EnergyLedger Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var data = JsonSerializer.Deserialize<EnergyData>(File.ReadAllText(path));
                if (data is not null)
                {
                    data.Days ??= new();
                    if (!(data.TariffPerKwh > 0 && data.TariffPerKwh < 50)) data.TariffPerKwh = DefaultTariff;
                    return new EnergyLedger(path, data);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new EnergyLedger(path);
    }

    public void Save()
    {
        if (_path is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Data));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public EnergyDay Day(DateOnly date)
    {
        var key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var day = Data.Days.FirstOrDefault(d => d.Date == key);
        if (day is null)
        {
            day = new EnergyDay { Date = key };
            Data.Days.Add(day);
            Prune(date);
        }
        return day;
    }

    /// <summary>
    /// Soma uma leitura. <paramref name="awakeSeconds"/> é o tempo acordado do Windows agora; o intervalo desde a leitura anterior
    /// é a diferença. Sem leitura de energia (os dois nulos), o tempo conta como ligado sem medição.
    /// </summary>
    public void AddMeasured(DateTime now, double awakeSeconds, double? cpuWatts, double? gpuWatts)
    {
        double seconds = awakeSeconds - Data.AwakeCoveredSeconds;
        Data.AwakeCoveredSeconds = Math.Max(Data.AwakeCoveredSeconds, awakeSeconds);
        if (seconds <= 0 || seconds > MaxSampleGap.TotalSeconds) return;

        var day = Day(DateOnly.FromDateTime(now));
        double hours = seconds / 3600;
        if (cpuWatts is null && gpuWatts is null)
        {
            day.UnmeasuredMinutes += seconds / 60;
            return;
        }
        day.CpuWh += Clamp(cpuWatts) * hours;
        day.GpuWh += Clamp(gpuWatts) * hours;
        day.MeasuredMinutes += seconds / 60;
    }

    /// <summary>
    /// Ao abrir o programa: conta o tempo em que o PC ficou ligado sem o programa. <paramref name="bootTime"/> é a hora do boot e
    /// <paramref name="awakeSeconds"/> o tempo acordado desde o boot (sem a suspensão). Numa sessão nova do Windows, conta tudo desde
    /// o boot; na mesma sessão, só o que passou desde a última leitura.
    /// </summary>
    public void CatchUp(DateTime now, DateTime bootTime, double awakeSeconds)
    {
        var key = new DateTime(bootTime.Year, bootTime.Month, bootTime.Day, bootTime.Hour, bootTime.Minute, 0, bootTime.Kind);
        bool sameSession = Data.BootKey is DateTime old && Math.Abs((old - key).TotalMinutes) <= 2;
        double covered = sameSession ? Math.Min(Data.AwakeCoveredSeconds, awakeSeconds) : 0;
        double gap = Math.Max(0, awakeSeconds - covered);
        Data.BootKey = key;
        Data.AwakeCoveredSeconds = awakeSeconds;
        if (gap < 60) return;

        // o intervalo termina agora; reparte pelos dias que ele cruza (ligado desde ontem à noite, por exemplo)
        var end = now;
        var start = now.AddSeconds(-gap);
        while (start < end)
        {
            var nextMidnight = start.Date.AddDays(1);
            var stop = nextMidnight < end ? nextMidnight : end;
            Day(DateOnly.FromDateTime(start)).UnmeasuredMinutes += (stop - start).TotalMinutes;
            start = stop;
        }
    }

    private static double Clamp(double? watts) => watts is double w && w > 0 && w < 2000 ? w : 0;

    private void Prune(DateOnly today)
    {
        var limit = today.AddDays(-KeepDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Data.Days.RemoveAll(d => string.CompareOrdinal(d.Date, limit) < 0);
    }
}
