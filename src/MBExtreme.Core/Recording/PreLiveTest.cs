namespace MBExtreme.Core.Recording;

/// <summary>
/// Teste curto da internet antes de entrar no ar: mede o envio e escolhe a taxa que a conexão aguenta (70% do envio, menos o áudio),
/// sem passar do máximo da plataforma. Não repete a cada live: vale por algumas horas.
/// </summary>
public static class PreLiveTest
{
    public static readonly TimeSpan ValidFor = TimeSpan.FromHours(6);

    public static bool NeedsTest(DateTime? lastTest, DateTime now) => lastTest is not { } last || now - last > ValidFor || now < last;

    /// <summary>Limite da taxa (Mbps) depois do teste. Se a pessoa já escolheu um limite menor, ele fica.</summary>
    public static int ChooseCap(double uploadMbps, int audioKbps, int currentCapMbps, int platformMaxMbps)
    {
        if (uploadMbps <= 0) return currentCapMbps;
        int fit = StreamPlan.FitToUpload(uploadMbps, audioKbps);
        int limit = platformMaxMbps > 0 ? Math.Min(fit, platformMaxMbps) : fit;
        return currentCapMbps <= 0 || currentCapMbps > limit ? limit : currentCapMbps;
    }

    /// <summary>Frase para a barra de estado depois do teste.</summary>
    public static string Message(double uploadMbps, int capMbps, int previousCapMbps) =>
        capMbps == previousCapMbps
            ? $"Internet testada: envio de {uploadMbps:0.#} Mbps. A taxa da live ({capMbps} Mbps) já cabe."
            : $"Internet testada: envio de {uploadMbps:0.#} Mbps. Taxa da live ajustada para até {capMbps} Mbps, para não travar.";
}
