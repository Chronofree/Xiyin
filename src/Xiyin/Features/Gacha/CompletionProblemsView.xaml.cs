using Microsoft.UI.Xaml.Controls;

namespace Xiyin.Features.Gacha;

// 表格填错时列出全部问题
public sealed partial class CompletionProblemsView : UserControl
{
    public CompletionProblemsView()
    {
        InitializeComponent();
    }

    // 显示前设置
    public IReadOnlyList<string> Lines { get; set; } = [];
}
