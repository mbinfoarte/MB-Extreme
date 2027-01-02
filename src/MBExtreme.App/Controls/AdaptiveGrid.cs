using System.Windows;
using System.Windows.Controls;

namespace MBExtreme.UI.Controls;

/// <summary>
/// Grade que se ajusta ao tamanho da janela: coloca quantas colunas couberem (cada uma com pelo menos <see cref="MinItemWidth"/>)
/// e deixa os cartões da mesma linha com a mesma altura. Num monitor largo cabem muitas colunas; num notebook, duas ou três.
/// </summary>
public sealed class AdaptiveGrid : Panel
{
    public double MinItemWidth { get; init; } = 260;
    /// <summary>Largura máxima de cada cartão: com poucos itens eles não esticam pela tela toda.</summary>
    public double MaxItemWidth { get; init; } = double.PositiveInfinity;
    public double Gap { get; init; } = 10;

    private double _itemWidth;
    private int _columns = 1;

    private void Plan(double width)
    {
        if (double.IsInfinity(width) || width <= 0) width = MinItemWidth * Math.Max(1, InternalChildren.Count);
        (_columns, _itemWidth) = MBExtreme.Core.Windows.GridPlan.Fit(width, InternalChildren.Count, MinItemWidth, MaxItemWidth, Gap);
    }

    protected override Size MeasureOverride(Size available)
    {
        Plan(available.Width);
        double total = 0, row = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Measure(new Size(_itemWidth, double.PositiveInfinity));
            row = Math.Max(row, InternalChildren[i].DesiredSize.Height);
            if ((i + 1) % _columns == 0 || i == InternalChildren.Count - 1) { total += row + (total > 0 ? Gap : 0); row = 0; }
        }
        double used = _columns * _itemWidth + (_columns - 1) * Gap;
        return new Size(double.IsInfinity(available.Width) ? used : Math.Min(used, available.Width), total);
    }

    protected override Size ArrangeOverride(Size final)
    {
        Plan(final.Width);
        double y = 0;
        for (int i = 0; i < InternalChildren.Count; i += _columns)
        {
            int end = Math.Min(i + _columns, InternalChildren.Count);
            double height = 0;
            for (int k = i; k < end; k++) height = Math.Max(height, InternalChildren[k].DesiredSize.Height);
            for (int k = i; k < end; k++) InternalChildren[k].Arrange(new Rect((k - i) * (_itemWidth + Gap), y, _itemWidth, height));
            y += height + Gap;
        }
        return final;
    }
}
