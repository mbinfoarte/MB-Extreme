using System.Globalization;

namespace MBExtreme.Core.Energy;

public enum EnergyPeriodKind { Week, Month }

/// <summary>Uma semana (segunda a domingo) ou um mês do calendário. <see cref="End"/> é o dia seguinte ao último.</summary>
public sealed record EnergyPeriod(EnergyPeriodKind Kind, DateOnly Start, DateOnly End)
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static EnergyPeriod Week(DateOnly day)
    {
        int back = ((int)day.DayOfWeek + 6) % 7;   // segunda = 0
        var start = day.AddDays(-back);
        return new(EnergyPeriodKind.Week, start, start.AddDays(7));
    }

    public static EnergyPeriod Month(DateOnly day)
    {
        var start = new DateOnly(day.Year, day.Month, 1);
        return new(EnergyPeriodKind.Month, start, start.AddMonths(1));
    }

    public static EnergyPeriod Of(EnergyPeriodKind kind, DateOnly day) => kind == EnergyPeriodKind.Week ? Week(day) : Month(day);

    public EnergyPeriod Previous() => Of(Kind, Start.AddDays(-1));

    public EnergyPeriod Next() => Of(Kind, End);

    public int Length => End.DayNumber - Start.DayNumber;

    public bool Contains(DateOnly day) => day >= Start && day < End;

    /// <summary>"dezembro de 2026" ou "15 a 21 de dez." (com o mês dos dois lados quando a semana vira o mês).</summary>
    public string Label
    {
        get
        {
            if (Kind == EnergyPeriodKind.Month) return Start.ToString("MMMM 'de' yyyy", Br);
            var last = End.AddDays(-1);
            string Mon(DateOnly d) => d.ToString("MMM", Br).TrimEnd('.') + ".";
            return Start.Month == last.Month
                ? $"{Start.Day} a {last.Day} de {Mon(last)}"
                : $"{Start.Day} de {Mon(Start)} a {last.Day} de {Mon(last)}";
        }
    }

    /// <summary>"semana passada" / "novembro", para a comparação.</summary>
    public string ShortLabel => Kind == EnergyPeriodKind.Month ? Start.ToString("MMMM", Br) : "a semana anterior";
}

/// <summary>Como estimar o que não tem sensor.</summary>
public sealed record EnergyModel(double BaseWatts, double PsuEfficiency, double FallbackWatts)
{
    /// <summary>PC de mesa: placa-mãe, memória, discos e ventoinhas ~45 W; fonte com ~87% de eficiência.</summary>
    public static EnergyModel Desktop { get; } = new(45, 0.87, 120);

    /// <summary>Notebook: o resto gasta pouco e o carregador é mais eficiente.</summary>
    public static EnergyModel Notebook { get; } = new(10, 0.90, 35);
}

public sealed record EnergyDayRow(DateOnly Date, double Kwh, double EstimatedKwh, double Hours);

public sealed record EnergyReport(
    EnergyPeriod Period,
    double Kwh,
    double CpuKwh,
    double GpuKwh,
    double RestKwh,
    double EstimatedKwh,
    double Hours,
    double MeasuredHours,
    double Cost,
    double? AverageWatts,
    double? ProjectedCost,
    double? PreviousKwh,
    IReadOnlyList<EnergyDayRow> Days,
    string Tip)
{
    public bool HasData => Hours > 0.01;

    /// <summary>Variação em relação ao período anterior, em %. Nulo sem base de comparação.</summary>
    public double? ChangePercent => PreviousKwh is double p && p > 0.05 && HasData ? (Kwh - p) / p * 100 : null;

    public double DaysWithData => Days.Count(d => d.Hours > 0.01);
}

/// <summary>Monta o relatório de uma semana ou de um mês a partir do histórico.</summary>
public static class EnergyReporter
{
    public static EnergyReport Build(EnergyData data, EnergyPeriod period, EnergyModel model, DateOnly today)
    {
        var byDate = data.Days
            .Select(d => (Ok: DateOnly.TryParseExact(d.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date), date, d))
            .Where(x => x.Ok)
            .GroupBy(x => x.date)
            .ToDictionary(g => g.Key, g => g.Last().d);

        // média na tomada quando medido: de todo o histórico; sem nada medido, um valor típico
        double avgWatts = AverageWallWatts(byDate.Values, model) ?? model.FallbackWatts;

        var t = Totals(byDate, period, model, avgWatts);
        double tariff = data.TariffPerKwh > 0 ? data.TariffPerKwh : EnergyLedger.DefaultTariff;
        double cost = t.Kwh * tariff;

        // previsão: só para o período em andamento, pela média dos dias já passados (hoje inclusive)
        double? projected = null;
        if (period.Contains(today) && t.Kwh > 0)
        {
            double elapsed = today.DayNumber - period.Start.DayNumber + 1;
            projected = cost / elapsed * period.Length;
        }

        var prev = period.Previous();
        double? prevKwh = byDate.Keys.Any(prev.Contains) ? Totals(byDate, prev, model, avgWatts).Kwh : null;

        var report = new EnergyReport(period, t.Kwh, t.Cpu, t.Gpu, t.Rest, t.Est, t.Hours, t.MeasuredHours, cost,
            t.Hours > 0.01 ? t.Kwh * 1000 / t.Hours : null, projected, prevKwh, t.Rows, "");
        return report with { Tip = TipFor(report) };
    }

    private sealed record PeriodTotals(double Cpu, double Gpu, double Rest, double Est, double Hours, double MeasuredHours, List<EnergyDayRow> Rows)
    {
        public double Kwh => Cpu + Gpu + Rest + Est;
    }

    private static PeriodTotals Totals(IReadOnlyDictionary<DateOnly, EnergyDay> byDate, EnergyPeriod period, EnergyModel model, double avgWatts)
    {
        double cpu = 0, gpu = 0, rest = 0, est = 0, hours = 0, measuredHours = 0;
        var rows = new List<EnergyDayRow>();
        for (var day = period.Start; day < period.End; day = day.AddDays(1))
        {
            if (!byDate.TryGetValue(day, out var d)) { rows.Add(new(day, 0, 0, 0)); continue; }
            var (c, g, r) = Split(d, model);
            double e = d.UnmeasuredMinutes / 60 * avgWatts / 1000;
            double h = (d.MeasuredMinutes + d.UnmeasuredMinutes) / 60;
            cpu += c; gpu += g; rest += r; est += e; hours += h; measuredHours += d.MeasuredMinutes / 60;
            rows.Add(new(day, c + g + r + e, e, h));
        }
        return new(cpu, gpu, rest, est, hours, measuredHours, rows);
    }

    /// <summary>CPU e GPU medidas; o resto é a base do PC mais a perda da fonte sobre tudo.</summary>
    private static (double Cpu, double Gpu, double Other) Split(EnergyDay d, EnergyModel model)
    {
        double cpu = d.CpuWh / 1000, gpu = d.GpuWh / 1000;
        double baseKwh = model.BaseWatts * d.MeasuredMinutes / 60 / 1000;
        double dc = cpu + gpu + baseKwh;
        double loss = dc / model.PsuEfficiency - dc;
        return (cpu, gpu, baseKwh + loss);
    }

    private static double? AverageWallWatts(IEnumerable<EnergyDay> days, EnergyModel model)
    {
        double kwh = 0, hours = 0;
        foreach (var d in days)
        {
            if (d.MeasuredMinutes <= 0) continue;
            var (c, g, r) = Split(d, model);
            kwh += c + g + r;
            hours += d.MeasuredMinutes / 60;
        }
        return hours >= 0.25 ? kwh * 1000 / hours : null;
    }

    private static string TipFor(EnergyReport r)
    {
        if (!r.HasData)
            return "Ainda não há medição neste período. Deixe o MB Extreme aberto ou na bandeja para o relatório se encher sozinho.";
        double measured = r.CpuKwh + r.GpuKwh + r.RestKwh;
        double hoursPerDay = r.Hours / Math.Max(1, r.DaysWithData);
        if (measured > 0 && r.GpuKwh / measured >= 0.45)
            return "A placa de vídeo é a maior parte do gasto. Limitar o FPS dos jogos ao valor do monitor reduz o consumo sem perder fluidez.";
        if (hoursPerDay >= 12)
            return "O PC fica ligado mais de 12 horas por dia. Deixar o Windows suspender após 30 minutos sem uso economiza bastante.";
        if (r.EstimatedKwh > measured)
            return "A maior parte deste período foi estimada. Para medir de verdade, deixe o MB Extreme iniciar com o Windows, na bandeja.";
        if (r.AverageWatts is double w && w >= 250)
            return "O consumo médio está alto. Use o plano de energia Equilibrado quando não estiver jogando.";
        return "O consumo está dentro do esperado. Desligar o PC à noite, em vez de deixar ligado, é a maior economia.";
    }
}
