using MBExtreme.Core.Energy;
using Xunit;

namespace MBExtreme.Core.Tests;

public class EnergiaTests
{
    private static readonly EnergyModel Model = new(BaseWatts: 50, PsuEfficiency: 1.0, FallbackWatts: 100);

    [Fact]
    public void Leituras_somam_watt_hora_por_dia()
    {
        var ledger = new EnergyLedger();
        var now = new DateTime(2026, 12, 18, 10, 0, 0);
        ledger.CatchUp(now, now.AddSeconds(-30), 30);                // programa abriu 30 s após o boot: não conta como fechado
        for (int i = 1; i <= 60; i++)                                // 1 hora, uma leitura por minuto
            ledger.AddMeasured(now.AddMinutes(i), 30 + i * 60, cpuWatts: 100, gpuWatts: 200);

        var day = ledger.Day(new DateOnly(2026, 12, 18));
        Assert.Equal(100, day.CpuWh, 3);
        Assert.Equal(200, day.GpuWh, 3);
        Assert.Equal(60, day.MeasuredMinutes, 3);
        Assert.Equal(0, day.UnmeasuredMinutes, 3);
    }

    [Fact]
    public void Suspensao_e_leitura_sem_energia_nao_viram_consumo_medido()
    {
        var ledger = new EnergyLedger();
        var now = new DateTime(2026, 12, 18, 10, 0, 0);
        ledger.CatchUp(now, now, 0);
        ledger.AddMeasured(now.AddMinutes(1), 60, null, null);       // sensor sem energia: ligado, sem medição
        ledger.AddMeasured(now.AddHours(5), 60 + 3600, 100, 100);    // pulo de 1 hora acordado: descartado
        var day = ledger.Day(new DateOnly(2026, 12, 18));
        Assert.Equal(1, day.UnmeasuredMinutes, 3);
        Assert.Equal(0, day.MeasuredMinutes, 3);
        Assert.Equal(0, day.CpuWh, 3);
    }

    [Fact]
    public void Programa_fechado_conta_como_ligado_sem_medicao_e_cruza_a_meia_noite()
    {
        var ledger = new EnergyLedger();
        var boot = new DateTime(2026, 12, 17, 23, 0, 0);
        var now = new DateTime(2026, 12, 18, 1, 0, 0);
        ledger.CatchUp(now, boot, 7200);                             // ligado às 23h, programa aberto à 1h
        Assert.Equal(60, ledger.Day(new DateOnly(2026, 12, 17)).UnmeasuredMinutes, 3);
        Assert.Equal(60, ledger.Day(new DateOnly(2026, 12, 18)).UnmeasuredMinutes, 3);

        // reabrir na mesma sessão do Windows só conta o tempo novo
        ledger.CatchUp(now.AddMinutes(30), boot, 7200 + 1800);
        Assert.Equal(90, ledger.Day(new DateOnly(2026, 12, 18)).UnmeasuredMinutes, 3);
    }

    [Fact]
    public void Relatorio_do_mes_soma_kwh_custo_e_resto_do_pc()
    {
        var data = new EnergyData { TariffPerKwh = 1.0 };
        data.Days.Add(new EnergyDay { Date = "2026-12-01", CpuWh = 100, GpuWh = 200, MeasuredMinutes = 60 });   // 0,35 kWh com a base de 50 W
        data.Days.Add(new EnergyDay { Date = "2026-12-02", UnmeasuredMinutes = 120 });                          // 2 h sem medição
        data.Days.Add(new EnergyDay { Date = "2026-11-30", CpuWh = 1000, MeasuredMinutes = 60 });               // fora do mês

        var r = EnergyReporter.Build(data, EnergyPeriod.Month(new DateOnly(2026, 12, 18)), Model, new DateOnly(2026, 12, 18));
        Assert.Equal(0.1, r.CpuKwh, 3);
        Assert.Equal(0.2, r.GpuKwh, 3);
        Assert.Equal(0.05, r.RestKwh, 3);
        Assert.Equal(1.4, r.EstimatedKwh, 3);     // média medida de todo o histórico: (0,35 + 1,05) kWh em 2 h = 700 W, vezes 2 h
        Assert.Equal(3, r.Hours, 3);
        Assert.Equal(31, r.Days.Count);
        Assert.Equal(r.Kwh, r.Cost, 6);
        Assert.NotNull(r.PreviousKwh);
        Assert.NotNull(r.ProjectedCost);
    }

    [Fact]
    public void Semana_vai_de_segunda_a_domingo_e_tem_nome_curto()
    {
        var w = EnergyPeriod.Week(new DateOnly(2026, 12, 18));       // sexta
        Assert.Equal(new DateOnly(2026, 12, 14), w.Start);
        Assert.Equal(7, w.Length);
        Assert.Equal("14 a 20 de dez.", w.Label);
        Assert.Equal("28 de dez. a 3 de jan.", EnergyPeriod.Week(new DateOnly(2026, 12, 30)).Label);
        Assert.Equal("dezembro de 2026", EnergyPeriod.Month(new DateOnly(2026, 12, 5)).Label);
        Assert.Equal(new DateOnly(2026, 11, 1), EnergyPeriod.Month(new DateOnly(2026, 12, 5)).Previous().Start);
    }

    [Fact]
    public void Sem_dados_o_relatorio_fica_zerado_com_dica()
    {
        var r = EnergyReporter.Build(new EnergyData(), EnergyPeriod.Week(new DateOnly(2026, 12, 18)), EnergyModel.Desktop, new DateOnly(2026, 12, 18));
        Assert.False(r.HasData);
        Assert.Equal(0, r.Kwh);
        Assert.Null(r.ChangePercent);
        Assert.Contains("bandeja", r.Tip);
    }

    [Fact]
    public void Arquivo_salva_e_carrega()
    {
        var path = Path.Combine(Path.GetTempPath(), $"energia-{Guid.NewGuid():N}.json");
        try
        {
            var ledger = EnergyLedger.Load(path);
            ledger.Data.TariffPerKwh = 1.12;
            ledger.Day(new DateOnly(2026, 12, 18)).CpuWh = 42;
            ledger.Save();
            var again = EnergyLedger.Load(path);
            Assert.Equal(1.12, again.Data.TariffPerKwh, 6);
            Assert.Equal(42, again.Day(new DateOnly(2026, 12, 18)).CpuWh, 6);
        }
        finally { File.Delete(path); }
    }
}
