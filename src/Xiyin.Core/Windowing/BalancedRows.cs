namespace Xiyin.Core.Windowing;

public static class BalancedRows
{
    public static IReadOnlyList<int> Split(int count, double width, double minItemWidth, double spacing)
    {
        if (count <= 0)
        {
            return Array.Empty<int>();
        }

        var perRow = double.IsFinite(width)
            ? Math.Max(1, (int)Math.Floor((width + spacing) / (minItemWidth + spacing)))
            : count;
        var rows = (count + perRow - 1) / perRow;
        var baseCount = count / rows;
        var extra = count % rows;

        var result = new int[rows];
        for (var i = 0; i < rows; i++)
        {
            result[i] = baseCount + (i < extra ? 1 : 0);
        }

        return result;
    }

    public static double ItemWidth(int itemsInRow, double width, double spacing) =>
        itemsInRow <= 0 ? 0 : Math.Max(0, (width - (itemsInRow - 1) * spacing) / itemsInRow);
}