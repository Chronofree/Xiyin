using System.Globalization;

namespace Xiyin.Core.Common;

// 数字从旧值滚动到新值；小数位数、千位分隔和单位按新值的写法
public sealed class RollingNumber
{
    private readonly double _from;
    private readonly double _to;
    private readonly string _toText;
    private readonly string _format;
    private readonly string _unit;

    private RollingNumber(double from, double to, string toText, string format, string unit)
    {
        _from = from;
        _to = to;
        _toText = toText;
        _format = format;
        _unit = unit;
    }

    // 不是数字、单位不同或数值相同时返回 null，直接换文字就行
    public static RollingNumber? Between(string from, string to)
    {
        if (Parse(from) is not { } start
            || Parse(to) is not { } end
            || start.Unit != end.Unit
            || start.Value == end.Value)
        {
            return null;
        }

        return new RollingNumber(start.Value, end.Value, to, "N" + end.Decimals, end.Unit);
    }

    // progress 从 0 到 1，先快后慢
    public string At(double progress)
    {
        if (progress >= 1)
        {
            return _toText;
        }

        var eased = 1 - Math.Pow(1 - Math.Max(progress, 0), 3);
        return (_from + (_to - _from) * eased).ToString(_format, CultureInfo.InvariantCulture) + _unit;
    }

    private static (double Value, int Decimals, string Unit)? Parse(string text)
    {
        var unit = text.EndsWith('%') ? "%" : "";
        var digits = text[..^unit.Length];
        if (!double.TryParse(
                digits,
                NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var value))
        {
            return null;
        }

        var point = digits.IndexOf('.');
        return (value, point < 0 ? 0 : digits.Length - point - 1, unit);
    }
}
