using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;
using Xiyin.Controls;
using Xiyin.Core.Theming;
using Xiyin.Themes;

namespace Xiyin.Features.Setting;

public sealed partial class SettingPage : Page
{
    public SettingViewModel ViewModel { get; } = App.Services.GetRequiredService<SettingViewModel>();

    public SettingPage()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            ViewModel.Load();
            PlayEnter();
        };
    }

    // 分组标题和设置项依次上浮；超过一屏的部分不再加长等待
    private void PlayEnter()
    {
        for (var i = 0; i < SettingsPanel.Children.Count; i++)
        {
            MotionHelper.PlayCardEnter(SettingsPanel.Children[i], Motion.CardStagger / 2 * Math.Min(i, MaxStaggered));
        }
    }

    private const int MaxStaggered = 8;

    // 不让系统直接收起，改为带动画收起
    private void DirectoryRejected_Closing(InfoBar sender, InfoBarClosingEventArgs args)
    {
        args.Cancel = true;
        ViewModel.IsDirectoryRejected = false;
    }

    // “跟随壁纸 / 自动”只有一段：选中时序号 0，否则 -1
    public static int IndexWhen(bool selected) => selected ? 0 : -1;

    private int _themeVersion;

    // 等底块滑到位再换主题，截图里就是新位置，不会和换主题的淡出叠在一起；连点时只换最后一次
    private async void Theme_Selected(object sender, EventArgs e)
    {
        var index = ((SegmentedChoice)sender).SelectedIndex;
        var version = ++_themeVersion;
        if (MotionHelper.AnimationsEnabled)
        {
            await Task.Delay(Motion.SegmentSlide);
        }

        if (version == _themeVersion)
        {
            ViewModel.ThemeIndex = index;
        }
    }

    private void FollowAccent_Selected(object sender, EventArgs e) => ViewModel.SetAccentCommand.Execute("");

    private void AutoTextDark_Selected(object sender, EventArgs e) => ViewModel.SetTextDarkCommand.Execute("");

    private void AutoTextLight_Selected(object sender, EventArgs e) => ViewModel.SetTextLightCommand.Execute("");

    private void AccentFlyout_Opening(object sender, object e) =>
        AccentPicker.Color = ToColor(ViewModel.CurrentAccent);

    private void TextDarkFlyout_Opening(object sender, object e) =>
        TextDarkPicker.Color = ToColor(ViewModel.CurrentTextDark);

    private void TextLightFlyout_Opening(object sender, object e) =>
        TextLightPicker.Color = ToColor(ViewModel.CurrentTextLight);

    private void ApplyCustomAccent_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SetAccentCommand.Execute(ToHex(AccentPicker.Color));
        AccentFlyout.Hide();
    }

    private void ApplyCustomTextDark_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SetTextDarkCommand.Execute(ToHex(TextDarkPicker.Color));
        TextDarkFlyout.Hide();
    }

    private void ApplyCustomTextLight_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.SetTextLightCommand.Execute(ToHex(TextLightPicker.Color));
        TextLightFlyout.Hide();
    }

    private static Color ToColor(RgbColor color) => ColorHelper.FromArgb(0xFF, color.R, color.G, color.B);

    private static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}