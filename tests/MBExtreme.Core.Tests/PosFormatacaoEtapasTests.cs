using MBExtreme.Core.Install;
using Xunit;

namespace MBExtreme.Core.Tests;

/// <summary>Pós-formatação em 7 etapas: tempo estimado, resumo da barra, ativação e Windows Update.</summary>
public class PosFormatacaoEtapasTests
{
    [Fact]
    public void SeteEtapasNaOrdem()
    {
        Assert.Equal(new[] { "Proteção", "Windows Update", "Ativação", "Limpar o Windows", "Programas", "Configurações", "Revisar e executar" },
            PostInstallWizard.Steps.Select(s => s.Title).ToArray());
    }

    [Fact]
    public void TempoEResumo()
    {
        double min = PostInstallWizard.EstimateMinutes(true, 0, 5, new[] { 1.0, 1, 1, 4 });
        Assert.Equal(9.5, min, 3);
        Assert.Equal("2 etapas · 4 programas · 5 config. · ~10 min + Windows Update", PostInstallWizard.Summary(true, true, 0, 4, 5, min));
        Assert.Equal("1 app para remover · menos de 1 min", PostInstallWizard.Summary(false, false, 1, 0, 0, 0.3));
        Assert.Equal("Nada marcado", PostInstallWizard.Summary(false, false, 0, 0, 0, 0));
        Assert.Equal(1, PostInstallWizard.ProgramMinutes("Microsoft.VCRedist.2015+.x64"));
        Assert.Equal(4, PostInstallWizard.ProgramMinutes("Adobe.Acrobat.Reader.64-bit"));
        Assert.Equal("segundos", PostInstallWizard.TimeText(0.1));
        Assert.Equal("varia", PostInstallWizard.TimeText(-1));
        Assert.Equal("~3 min", PostInstallWizard.TimeText(2.2));
    }

    [Fact]
    public void Ativacao()
    {
        Assert.Equal(ActivationState.Activated, PostInstallWizard.ParseActivation("1\r\n"));
        Assert.Equal(ActivationState.Activated, PostInstallWizard.ParseActivation("0,1"));
        Assert.Equal(ActivationState.NotActivated, PostInstallWizard.ParseActivation("5"));
        Assert.Equal(ActivationState.Unknown, PostInstallWizard.ParseActivation(""));
    }

    [Fact]
    public void WindowsUpdate()
    {
        Assert.Null(PostInstallWizard.ParseUpdateTitles("erro"));
        Assert.Empty(PostInstallWizard.ParseUpdateTitles("MBX-OK\r\n")!);
        Assert.Equal(new[] { "KB5048667", "Driver de vídeo" }, PostInstallWizard.ParseUpdateTitles("aviso\nMBX-OK\nKB5048667\n\nDriver de vídeo\n"));

        var r = PostInstallWizard.ParseInstall("lixo\r\nMBX|7|1|2\r\n");
        Assert.NotNull(r);
        Assert.Equal(7, r!.Count);
        Assert.True(r.RebootRequired);
        Assert.True(r.Ok);
        Assert.False(PostInstallWizard.ParseInstall("MBX|3|0|4")!.Ok);
        Assert.Null(PostInstallWizard.ParseInstall("nada"));
    }
}
