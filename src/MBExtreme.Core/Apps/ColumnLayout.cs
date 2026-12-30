namespace MBExtreme.Core.Apps;

/// <summary>Divide blocos em colunas de altura parecida, sem mudar a ordem (cada coluna continua de onde a anterior parou).</summary>
public static class ColumnLayout
{
    /// <summary>A coluna de cada bloco, com a coluna mais alta sendo a menor possível.</summary>
    public static IReadOnlyList<int> Split(IReadOnlyList<int> heights, int columns)
    {
        if (heights.Count == 0) return Array.Empty<int>();
        columns = Math.Max(1, columns);
        int low = heights.Max(), high = heights.Sum();
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (Place(heights, middle)[^1] < columns) high = middle; else low = middle + 1;
        }
        return Place(heights, low);
    }

    private static int[] Place(IReadOnlyList<int> heights, int limit)
    {
        var result = new int[heights.Count];
        int column = 0, used = 0;
        for (int i = 0; i < heights.Count; i++)
        {
            if (used > 0 && used + heights[i] > limit) { column++; used = 0; }
            used += heights[i];
            result[i] = column;
        }
        return result;
    }
}
