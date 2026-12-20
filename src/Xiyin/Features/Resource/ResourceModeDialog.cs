using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Resource;

namespace Xiyin.Features.Resource;

// 预下载、更新前选全量或精简：两张卡片二选一，下方显示所选模式的下载量和所需空间
public sealed partial class ResourceModeDialog : ContentDialog
{
    private readonly ResourceCheckResult _check;
    private readonly long? _freeBytes;
    private readonly Border _full;
    private readonly Border _minimal;
    private readonly TextBlock _space = GameDialogs.Note();

    public ResourceMode Mode { get; private set; } = ResourceMode.Full;

    public ResourceModeDialog(ResourceOperation operation, ResourceCheckResult check, long? freeBytes)
    {
        _check = check;
        _freeBytes = freeBytes;
        Title = operation == ResourceOperation.Predownload ? $"预下载 {check.TargetVersion}" : $"更新到 {check.TargetVersion}";
        PrimaryButtonText = "开始";
        CloseButtonText = "取消";
        DefaultButton = ContentDialogButton.Primary;

        var cards = new Grid { ColumnSpacing = 12 };
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _full = AddCard(cards, 0, ResourceMode.Full, "全量", "下载全部资源");
        _minimal = AddCard(cards, 1, ResourceMode.Minimal, "精简", "只下载进入游戏所需的资源，其余场景和剧情资源进入游戏后按账号进度下载");

        Content = new StackPanel { MinWidth = 460, Spacing = 12, Children = { cards, _space } };
        Select(ResourceMode.Full);
    }

    // 卡片是按钮，选中时内层边框用强调色
    private Border AddCard(Grid cards, int column, ResourceMode mode, string title, string description)
    {
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(GameDialogs.Label(title));
        var size = GameDialogs.Label(ResourceText.Size(ResourceSpace.SizesOf(_check, mode).Download));
        Grid.SetColumn(size, 1);
        header.Children.Add(size);

        var frame = new Border
        {
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 12, 14, 12),
            Child = new StackPanel { Spacing = 6, Children = { header, GameDialogs.Note(description) } },
        };
        var card = new Button
        {
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = frame,
        };
        card.Click += (_, _) => Select(mode);
        Grid.SetColumn(card, column);
        cards.Children.Add(card);
        return frame;
    }

    private void Select(ResourceMode mode)
    {
        Mode = mode;
        var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        var none = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _full.BorderBrush = mode == ResourceMode.Full ? accent : none;
        _minimal.BorderBrush = mode == ResourceMode.Minimal ? accent : none;

        var (download, required) = ResourceSpace.SizesOf(_check, mode);
        var enough = ResourceSpace.Enough(_check, ResourceStaging.None, _freeBytes, mode);
        _space.Text = $"下载 {ResourceText.Size(download)} · 需要可用空间 {ResourceText.Size(required)}"
            + (_freeBytes is { } free ? $"\n磁盘剩余 {ResourceText.Size(free)}" + (enough ? "" : " · 空间不足") : "");
        if (enough)
        {
            _space.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            _space.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
        }

        IsPrimaryButtonEnabled = enough;
    }
}
