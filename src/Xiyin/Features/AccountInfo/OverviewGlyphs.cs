using Xiyin.Core.Community;

namespace Xiyin.Features.AccountInfo;

// 概览里没有官方图标时用的图标
public static class OverviewGlyphs
{
    public static string Of(OverviewIcon icon) => icon switch
    {
        OverviewIcon.Stamina => "\uE945",
        OverviewIcon.StoredStamina => "\uE83F",
        OverviewIcon.Liveness => "\uE9D9",
        OverviewIcon.Radio => "\uEC05",
        _ => "",
    };
}
