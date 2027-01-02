namespace MBExtreme.Core.Windows;

/// <summary>Conta das colunas que cabem numa largura (avisos do Painel, papéis de parede).</summary>
public static class GridPlan
{
    public static (int Columns, double ItemWidth) Fit(double width, int items, double minWidth, double maxWidth, double gap)
    {
        int fit = Math.Max(1, (int)Math.Floor((width + gap) / (minWidth + gap)));
        // com poucos itens, divide a largura só entre eles (até o limite de cada cartão)
        int columns = Math.Max(1, Math.Min(fit, Math.Max(1, items)));
        double item = (width - (columns - 1) * gap) / columns;
        return (columns, Math.Max(1, Math.Min(item, maxWidth)));
    }
}
