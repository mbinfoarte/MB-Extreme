namespace MBExtreme.Core.Recording;

/// <summary>Atraso do som da placa de captura: algumas placas entregam o som antes da imagem, e o atraso põe os dois juntos de novo.</summary>
public static class AudioDelay
{
    /// <summary>Maior atraso aceito, em milissegundos.</summary>
    public const int MaxMs = 500;

    /// <summary>Opções da tela, em milissegundos.</summary>
    public static readonly int[] Choices = { 0, 50, 100, 150, 200, 300, 500 };

    public static int Clamp(int milliseconds) => Math.Clamp(milliseconds, 0, MaxMs);

    /// <summary>Quantos bytes de silêncio valem esse atraso, sempre um número inteiro de quadros de áudio.</summary>
    public static int SilenceBytes(int bytesPerSecond, int blockAlign, int milliseconds)
    {
        if (bytesPerSecond <= 0 || blockAlign <= 0) return 0;
        long bytes = (long)bytesPerSecond * Clamp(milliseconds) / 1000;
        return (int)(bytes - bytes % blockAlign);
    }

    /// <summary>Texto do botão: "Sem atraso" ou "100 ms".</summary>
    public static string Label(int milliseconds) => milliseconds <= 0 ? "Sem atraso" : milliseconds + " ms";
}
