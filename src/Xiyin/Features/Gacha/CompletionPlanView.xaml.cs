using Microsoft.UI.Xaml.Controls;

namespace Xiyin.Features.Gacha;

// 导入补全的记录前的确认内容，属性在显示前设置
public sealed partial class CompletionPlanView : UserControl
{
    private const int MaxWarnings = 4;

    public CompletionPlanView()
    {
        InitializeComponent();
    }

    public string AccountText { get; set; } = "";

    public string ManualText { get; set; } = "";

    public string SimulatedText { get; set; } = "";

    public string SkippedText { get; set; } = "";

    public IReadOnlyList<string> ChangeLines { get; set; } = [];

    public IReadOnlyList<string> WarningLines { get; set; } = [];

    public bool HasChanges => ChangeLines.Count > 0;

    public bool HasWarnings => WarningLines.Count > 0;

    // 太多时只列前几条，避免对话框超出窗口
    public string WarningText =>
        string.Join('\n', WarningLines.Take(MaxWarnings))
        + (WarningLines.Count > MaxWarnings ? $"\n另有 {WarningLines.Count - MaxWarnings} 处，请检查表格。" : "");
}
