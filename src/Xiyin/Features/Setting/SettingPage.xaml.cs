using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI;
using Xiyin.Controls;
using Xiyin.Core.Theming;
using Xiyin.Core.Windowing;
using Xiyin.Services;
using Xiyin.Themes;

namespace Xiyin.Features.Setting;

public sealed partial class SettingPage : Page
{
    public SettingViewModel ViewModel { get; } = App.Services.GetRequiredService<SettingViewModel>();

    public SettingPage()
    {
        InitializeComponent();
        ((RadioButton)GroupList.Children[0]).IsChecked = true;

        Loaded += (_, _) =>
        {
            ViewModel.Load();
            RefreshWindowSize();
            PlayEnter();
        };
        SizeChanged += (_, _) => RefreshWindowSize();
    }

    // 左侧分组和当前卡片依次上浮
    private void PlayEnter()
    {
        MotionHelper.PlayCardEnter(GroupNav, TimeSpan.Zero);
        MotionHelper.PlayCardEnter(GroupPanels.Children[_group], Motion.CardStagger);
    }

    // ===== 分组 =====

    private int _group;

    private void Group_Checked(object sender, RoutedEventArgs e)
    {
        var item = (RadioButton)sender;
        var index = GroupList.Children.IndexOf(item);
        if (index == _group)
        {
            return;
        }

        GroupPanels.Children[_group].Visibility = Visibility.Collapsed;
        _group = index;

        var panel = GroupPanels.Children[index];
        panel.Visibility = Visibility.Visible;
        GroupScroller.ChangeView(null, 0, null, disableAnimation: true);
        MotionHelper.SlideTo(GroupMark, new Vector3(0, item.ActualOffset.Y, 0), Motion.SelectionSlide, animate: true);
        MotionHelper.PlayCardEnter(panel, TimeSpan.Zero);
    }

    // 上下方向键切换分组
    private void GroupList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var step = e.Key switch
        {
            VirtualKey.Up => -1,
            VirtualKey.Down => 1,
            _ => 0,
        };
        if (step == 0)
        {
            return;
        }

        var next = (RadioButton)GroupList.Children[Math.Clamp(_group + step, 0, GroupList.Children.Count - 1)];
        next.IsChecked = true;
        next.Focus(FocusState.Keyboard);
        e.Handled = true;
    }

    public static Visibility VisibleUnless(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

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

    // ===== 窗口大小 =====

    private IReadOnlyList<WindowSizePreset> _sizes = [];

    private static MainWindow? Window => App.Services.GetRequiredService<WindowHost>().Current;

    // 窗口大小变了（包括拖动、换屏幕）就重新对一遍
    private void RefreshWindowSize()
    {
        if (Window is not { } window)
        {
            return;
        }

        var sizes = window.AvailableSizes();
        if (!sizes.SequenceEqual(_sizes))
        {
            _sizes = sizes;
            BuildSizeMenu();
        }

        var (width, height) = window.CurrentSize();
        var current = WindowLayout.IndexOfPreset(_sizes, width, height);
        WindowSizeButton.Content = current >= 0 ? _sizes[current].Text : WindowLayout.SizeText(width, height);
        for (var i = 0; i < WindowSizeMenu.Items.Count; i++)
        {
            ((RadioMenuFlyoutItem)WindowSizeMenu.Items[i]).IsChecked = i == current;
        }
    }

    // 用菜单而不是下拉框：下拉框收起后滚轮也会改选项，滚动页面时会误改窗口
    private void BuildSizeMenu()
    {
        WindowSizeMenu.Items.Clear();
        foreach (var size in _sizes)
        {
            var item = new RadioMenuFlyoutItem { Text = size.Text, GroupName = "WindowSize" };
            item.Click += (_, _) =>
            {
                Window?.ApplySize(size);
                RefreshWindowSize();
            };
            WindowSizeMenu.Items.Add(item);
        }
    }

    // 里面有账号信息，打开前提醒
    private async void OpenDataDirectory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = Dialogs.Create("打开数据文件夹", "数据文件夹中包含 UID 和加密的登录信息，请勿发送给他人。反馈问题时请在“关于”页导出日志。", "打开");
        if (await Dialogs.ShowAsync(dialog, this, "设置") == ContentDialogResult.Primary)
        {
            ViewModel.OpenDataDirectoryCommand.Execute(null);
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