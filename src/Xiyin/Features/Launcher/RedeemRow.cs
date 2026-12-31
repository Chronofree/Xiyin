using CommunityToolkit.Mvvm.ComponentModel;

namespace Xiyin.Features.Launcher;

// 待办列表里的一个兑换码
public sealed partial class RedeemRow(string code, bool isUsed) : ObservableObject
{
    public const string Copied = "已复制";
    public const string CopyFailed = "复制失败";

    public string Code { get; } = code;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnused), nameof(IsCopyDim), nameof(IsCopyNormal), nameof(UsedName))]
    public partial bool IsUsed { get; set; } = isUsed;

    // 鼠标在这一行上，不含方框
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCopyAccent), nameof(IsCopyDim), nameof(IsCopyNormal))]
    public partial bool IsHovered { get; set; }

    // 刚复制完的结果，过一会儿清空
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCopyAccent), nameof(IsCopyDim), nameof(IsCopyNormal), nameof(CopyText), nameof(CopyGlyph))]
    public partial string Result { get; set; } = "";

    public bool IsUnused => !IsUsed;

    // “复制”的三种颜色：主题色、标记后变淡、平时
    public bool IsCopyAccent => IsHovered || Result.Length > 0;

    public bool IsCopyDim => IsUsed && !IsCopyAccent;

    public bool IsCopyNormal => !IsUsed && !IsCopyAccent;

    public string CopyText => Result.Length > 0 ? Result : "复制";

    public string CopyGlyph => Result == Copied ? "\uE73E" : "\uE8C8";

    public string CopyName => $"复制兑换码 {Code}";

    public string UsedName => IsUsed ? $"取消已兑换：{Code}" : $"标记为已兑换：{Code}";
}
