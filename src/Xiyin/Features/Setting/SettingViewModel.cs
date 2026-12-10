using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.AppUpdate;
using Xiyin.Core.Community;
using Xiyin.Core.Game;
using Xiyin.Core.Home;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Core.Theming;
using Xiyin.Core.Wallpaper;
using Xiyin.Core.Windowing;
using Xiyin.Services;

namespace Xiyin.Features.Setting;

public sealed partial class SettingViewModel(
    IGameLauncher launcher,
    IGameLocator locator,
    IFolderPicker folderPicker,
    IImagePicker imagePicker,
    IProgramPicker programPicker,
    IWallpaperSettings wallpaperSettings,
    IHomeSettings homeSettings,
    WallpaperService wallpaperService,
    ThemeService themeService,
    IWindowSettings windowSettings,
    ISignSettings signSettings,
    IResourceSettings resourceSettings,
    ICacheCleaner cacheCleaner,
    DataPaths dataPaths,
    IAppUpdateService appUpdates) : ObservableObject
{
    private const double DefaultSpeedLimitMb = 10;
    private const double BytesPerMb = 1024 * 1024;
    private const string AutoBundleLabel = "自动（最高清晰度）";

    private bool _isLoading;

    private List<string?> _bundleNames = [null];


    // ===== 外观 =====
    // 序号和枚举的顺序一一对应：主题 0 跟随系统、1 浅色、2 深色。

    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    partial void OnThemeIndexChanged(int value) => SaveAppearance();

    private void SaveAppearance()
    {
        if (_isLoading || ThemeIndex < 0)
        {
            return;
        }

        themeService.Update(themeService.Current with { Theme = (ThemeMode)ThemeIndex });
    }


    // ===== 壁纸 =====
    // 序号和枚举的顺序一一对应：0 默认（官方当期）、1 自定义文件。

    [ObservableProperty]
    public partial int WallpaperSourceIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWallpaperDescription))]
    public partial string WallpaperDescription { get; set; } = "";

    public bool HasWallpaperDescription => WallpaperDescription.Length > 0;

    [ObservableProperty]
    public partial bool PlayVideo { get; set; }

    [ObservableProperty]
    public partial bool AutoCheckUpdate { get; set; }

    partial void OnAutoCheckUpdateChanged(bool value)
    {
        if (!_isLoading)
        {
            appUpdates.AutoCheck = value;
        }
    }

    partial void OnWallpaperSourceIndexChanged(int value)
    {
        if (_isLoading || value < 0)
        {
            return;
        }

        ApplyWallpaper(wallpaperSettings.Get() with { Source = (WallpaperSource)value });
    }

    partial void OnPlayVideoChanged(bool value)
    {
        if (_isLoading)
        {
            return;
        }

        ApplyWallpaper(wallpaperSettings.Get() with { PlayVideo = value });
    }

    [RelayCommand]
    private async Task PickWallpaperFileAsync()
    {
        var path = await imagePicker.PickWallpaperFileAsync();
        if (path is null)
        {
            return;
        }

        ApplyWallpaper(wallpaperSettings.Get() with { Source = WallpaperSource.Custom, CustomPath = path });

        _isLoading = true;
        try
        {
            WallpaperSourceIndex = (int)WallpaperSource.Custom;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void ApplyWallpaper(WallpaperOptions options)
    {
        wallpaperSettings.Save(options);
        RefreshWallpaperDescription();

        _ = wallpaperService.RefreshAsync();
    }

    private void RefreshWallpaperDescription()
    {
        var options = wallpaperSettings.Get();

        WallpaperDescription = options switch
        {
            { Source: WallpaperSource.Official } =>
                "",
            { CustomPath: null } =>
                "未选择文件，使用默认壁纸",
            { CustomPath: var path } when !WallpaperService.IsUsableCustomFile(path) =>
                $"文件不可用，使用默认壁纸：{Path.GetFileName(path)}",
            { CustomPath: var path } when WallpaperFormats.IsVideo(path) =>
                $"视频：{Path.GetFileName(path)}",
            { CustomPath: var path } =>
                $"图片：{Path.GetFileName(path)}",
        };

        WallpaperToolTip = options.Source == WallpaperSource.Custom ? options.CustomPath : null;
    }

    [ObservableProperty]
    public partial string? WallpaperToolTip { get; set; }

    // ===== 主页 =====

    /// <summary>“主页显示信息卡”开关</summary>
    [ObservableProperty]
    public partial bool ShowInfoCard { get; set; }

    partial void OnShowInfoCardChanged(bool value)
    {
        if (!_isLoading)
        {
            homeSettings.SetShowInfoCard(value);
        }
    }

    // ===== 社区 =====

    /// <summary>“自动签到”总开关，后台进程每次签到前读取</summary>
    [ObservableProperty]
    public partial bool AutoSign { get; set; }

    partial void OnAutoSignChanged(bool value)
    {
        if (!_isLoading)
        {
            signSettings.SetAutoSign(value);
        }
    }

    // ===== 窗口 =====
    // 序号：0 后台继续运行、1 退出汐音；-1 表示还没选过（关闭时询问）

    [ObservableProperty]
    public partial int CloseActionIndex { get; set; }

    partial void OnCloseActionIndexChanged(int value)
    {
        if (_isLoading || value < 0)
        {
            return;
        }

        windowSettings.SetCloseAction(value == 0 ? CloseAction.Tray : CloseAction.Exit);
    }

    // ===== 自定义颜色 =====

    private static readonly RgbColor DarkCardBackground = new(0x26, 0x28, 0x30);
    private static readonly RgbColor LightCardBackground = new(0xF2, 0xF2, 0xF4);

    // 和设置页上的色块一致
    private static readonly string[] AccentPresets = ["#2BA6B5", "#E07A5F", "#8B7BE0", "#5FA36A"];
    private static readonly string[] TextDarkPresets = ["#FFFFFF", "#F3EBDD", "#E3EEF5"];
    private static readonly string[] TextLightPresets = ["#1B1B1B", "#1E2A38", "#3A2A1E"];

    // 当前选中的颜色，""：跟随壁纸 / 自动
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAccentFollow), nameof(IsAccentCustom))]
    public partial string AccentHex { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextDarkAuto), nameof(IsTextDarkCustom))]
    public partial string TextDarkHex { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextLightAuto), nameof(IsTextLightCustom))]
    public partial string TextLightHex { get; set; } = "";

    public bool IsAccentFollow => AccentHex.Length == 0;

    public bool IsTextDarkAuto => TextDarkHex.Length == 0;

    public bool IsTextLightAuto => TextLightHex.Length == 0;

    public bool IsAccentCustom => IsCustom(AccentHex, AccentPresets);

    public bool IsTextDarkCustom => IsCustom(TextDarkHex, TextDarkPresets);

    public bool IsTextLightCustom => IsCustom(TextLightHex, TextLightPresets);

    private static bool IsCustom(string hex, string[] presets) =>
        hex.Length > 0 && !presets.Contains(hex, StringComparer.OrdinalIgnoreCase);

    // 字体颜色和卡片背景对比度偏低时的提醒，平时为空
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTextDarkWarning))]
    public partial string TextDarkWarning { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTextLightWarning))]
    public partial string TextLightWarning { get; set; } = "";

    public bool HasTextDarkWarning => TextDarkWarning.Length > 0;

    public bool HasTextLightWarning => TextLightWarning.Length > 0;

    [RelayCommand]
    private void SetAccent(string? hex) =>
        UpdateColors(themeService.Current with { AccentColor = RgbColor.TryParse(hex) });

    [RelayCommand]
    private void SetTextDark(string? hex) =>
        UpdateColors(themeService.Current with { TextColorDark = RgbColor.TryParse(hex) });

    [RelayCommand]
    private void SetTextLight(string? hex) =>
        UpdateColors(themeService.Current with { TextColorLight = RgbColor.TryParse(hex) });

    [RelayCommand]
    private void ResetColors() =>
        UpdateColors(themeService.Current with { AccentColor = null, TextColorDark = null, TextColorLight = null });

    public RgbColor CurrentAccent =>
        AccentResolver.Resolve(themeService.Current.AccentColor, themeService.WallpaperAccent, dark: true);

    public RgbColor CurrentTextDark => themeService.Current.TextColorDark ?? ColorMath.White;

    public RgbColor CurrentTextLight => themeService.Current.TextColorLight ?? ColorMath.NearBlack;

    private void UpdateColors(AppearanceOptions options)
    {
        themeService.Update(options);
        RefreshColors();
    }

    private void RefreshColors()
    {
        var options = themeService.Current;

        AccentHex = options.AccentColor?.ToHex() ?? "";
        TextDarkHex = options.TextColorDark?.ToHex() ?? "";
        TextLightHex = options.TextColorLight?.ToHex() ?? "";

        TextDarkWarning = ContrastWarning(CurrentTextDark, DarkCardBackground);
        TextLightWarning = ContrastWarning(CurrentTextLight, LightCardBackground);
    }

    private static string ContrastWarning(RgbColor text, RgbColor cardBackground)
    {
        var ratio = ColorMath.ContrastRatio(text, cardBackground);
        return ratio < 4.5 ? $"对比度 {ratio:0.0}:1，偏低，部分文字可能看不清" : "";
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GameDirectoryText))]
    public partial string? GameDirectory { get; set; }

    public string GameDirectoryText => GameDirectory ?? "未找到游戏";


    [ObservableProperty]
    public partial int GraphicsIndex { get; set; }

    [ObservableProperty]
    public partial string[] BundleLabels { get; set; } = [AutoBundleLabel];

    [ObservableProperty]
    public partial int SelectedBundleIndex { get; set; }

    [ObservableProperty]
    public partial string BundleHint { get; set; } = "";

    [ObservableProperty]
    public partial string ExtraArguments { get; set; } = "";

    // ===== 游戏启动程序 =====
    // 序号和枚举对应：0 默认、1 自定义

    private string? _customProgramPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomProgram))]
    public partial int ProgramIndex { get; set; }

    public bool IsCustomProgram => ProgramIndex == (int)LaunchProgram.Custom;

    [ObservableProperty]
    public partial string ProgramDescription { get; set; } = "";

    [ObservableProperty]
    public partial string? ProgramToolTip { get; set; }

    partial void OnProgramIndexChanged(int value)
    {
        if (_isLoading || value < 0)
        {
            return;
        }

        if (value == (int)LaunchProgram.Custom && string.IsNullOrWhiteSpace(_customProgramPath))
        {
            _ = PickProgramAsync();
            return;
        }

        SaveOptions();
        RefreshProgramDescription();
    }

    [RelayCommand]
    private async Task PickProgramAsync()
    {
        var path = await programPicker.PickProgramAsync();
        if (path is not null)
        {
            _customProgramPath = path;
        }

        var index = path is not null ? (int)LaunchProgram.Custom
            : string.IsNullOrWhiteSpace(_customProgramPath) ? (int)LaunchProgram.Default
            : ProgramIndex;

        _isLoading = true;
        try
        {
            ProgramIndex = index;
        }
        finally
        {
            _isLoading = false;
        }

        SaveOptions();
        RefreshProgramDescription();
    }

    private void RefreshProgramDescription()
    {
        if (!IsCustomProgram || string.IsNullOrWhiteSpace(_customProgramPath))
        {
            ProgramDescription = $"默认启动 {Xiyin.Core.Game.GameDirectory.StartExeName}";
            ProgramToolTip = null;
            return;
        }

        var name = Path.GetFileName(_customProgramPath);
        ProgramDescription = File.Exists(_customProgramPath)
            ? $"自定义：{name}"
            : $"自定义：{name}（文件不存在）";
        ProgramToolTip = _customProgramPath;
    }

    partial void OnGraphicsIndexChanged(int value) => SaveOptions();

    partial void OnSelectedBundleIndexChanged(int value) => SaveOptions();

    partial void OnExtraArgumentsChanged(string value) => SaveOptions();


    // ===== 下载 =====

    [ObservableProperty]
    public partial bool LimitSpeed { get; set; }

    // 每秒 MB，0.1–1000
    [ObservableProperty]
    public partial double SpeedLimitMb { get; set; } = DefaultSpeedLimitMb;

    partial void OnLimitSpeedChanged(bool value) => SaveSpeedLimit();

    partial void OnSpeedLimitMbChanged(double value) => SaveSpeedLimit();

    // 改了立即生效，后台进程会重新读取
    private void SaveSpeedLimit()
    {
        if (_isLoading || double.IsNaN(SpeedLimitMb))
        {
            return;
        }

        var mb = Math.Clamp(SpeedLimitMb, 0.1, 1000);
        resourceSettings.SetSpeedLimit(LimitSpeed ? (long)(mb * BytesPerMb) : null);
    }

    [ObservableProperty]
    public partial bool IsMessageOpen { get; set; }

    [ObservableProperty]
    public partial InfoBarSeverity MessageSeverity { get; set; }

    [ObservableProperty]
    public partial string MessageTitle { get; set; } = "";

    [ObservableProperty]
    public partial string MessageText { get; set; } = "";


    // ===== 应用文件 =====

    public string DataDirectory => dataPaths.DataDirectory;

    [ObservableProperty]
    public partial string CacheDescription { get; set; } = "正在统计…";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearCacheCommand))]
    public partial bool IsClearingCache { get; set; }

    [RelayCommand]
    private void OpenDataDirectory() =>
        Process.Start(new ProcessStartInfo { FileName = dataPaths.DataDirectory, UseShellExecute = true })?.Dispose();

    private async Task RefreshCacheAsync()
    {
        var bytes = await Task.Run(cacheCleaner.Measure);
        CacheDescription = CacheText.Summary(bytes);
    }

    // 结果直接写在说明里：页面顶部的提示条离这里太远
    [RelayCommand(CanExecute = nameof(CanClearCache))]
    private async Task ClearCacheAsync()
    {
        IsClearingCache = true;
        try
        {
            var result = await Task.Run(cacheCleaner.Clear);
            var notice = CacheText.Cleared(result);
            CacheDescription = notice.Text.Length > 0 ? $"{notice.Title} · {notice.Text}" : notice.Title;
        }
        finally
        {
            IsClearingCache = false;
        }
    }

    private bool CanClearCache() => !IsClearingCache;


    public void Load()
    {
        _ = RefreshCacheAsync();

        _isLoading = true;
        try
        {
            // ===== 外观 =====
            ThemeIndex = (int)themeService.Current.Theme;
            RefreshColors();

            // ===== 壁纸 =====
            WallpaperSourceIndex = (int)wallpaperSettings.Get().Source;
            PlayVideo = wallpaperSettings.Get().PlayVideo;
            AutoCheckUpdate = appUpdates.AutoCheck;
            RefreshWallpaperDescription();

            // ===== 主页 =====
            ShowInfoCard = homeSettings.GetShowInfoCard();

            // ===== 社区 =====
            AutoSign = signSettings.GetAutoSign();

            // ===== 下载 =====
            var limit = resourceSettings.GetSpeedLimit();
            LimitSpeed = limit is not null;
            SpeedLimitMb = limit is { } bytes ? Math.Round(bytes / BytesPerMb, 1) : DefaultSpeedLimitMb;

            // ===== 窗口 =====
            CloseActionIndex = windowSettings.GetCloseAction() switch
            {
                CloseAction.Tray => 0,
                CloseAction.Exit => 1,
                _ => -1,
            };

            GameDirectory = locator.Locate();

            var options = launcher.GetOptions();
            GraphicsIndex = (int)options.GraphicsApi;
            ExtraArguments = options.ExtraArguments ?? "";
            _customProgramPath = options.CustomProgramPath;
            ProgramIndex = (int)options.Program;
            RefreshProgramDescription();

            var installed = launcher.GetInstalledBundles();
            _bundleNames = [null, .. installed.Select(b => b.Name)];
            BundleLabels = [AutoBundleLabel, .. installed.Select(b => b.DisplayName)];

            var index = _bundleNames.FindIndex(
                name => name is not null && name.Equals(options.PreferredBundle, StringComparison.OrdinalIgnoreCase));
            SelectedBundleIndex = index >= 0 ? index : 0;

            BundleHint = installed.Count switch
            {
                0 => "未检测到已安装的包体",
                1 => $"已安装：{installed[0].DisplayName}",
                _ => $"已安装 {installed.Count} 个包体，默认使用清晰度最高的",
            };
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void SaveOptions()
    {
        if (_isLoading)
        {
            return;
        }

        var bundle = SelectedBundleIndex >= 0 && SelectedBundleIndex < _bundleNames.Count
            ? _bundleNames[SelectedBundleIndex]
            : null;

        launcher.SaveOptions(new LaunchOptions(
            (GraphicsApi)GraphicsIndex,
            string.IsNullOrWhiteSpace(ExtraArguments) ? null : ExtraArguments.Trim(),
            bundle,
            ProgramIndex == (int)LaunchProgram.Custom ? LaunchProgram.Custom : LaunchProgram.Default,
            _customProgramPath));
    }


    [RelayCommand]
    private async Task ChangeGameDirectoryAsync()
    {
        var selected = await folderPicker.PickFolderAsync();
        if (selected is null)
        {
            return;
        }

        if (locator.SetFromUserSelection(selected) is { } directory)
        {
            ShowMessage(InfoBarSeverity.Success, "游戏目录已更新", directory);
            Load();
        }
        else
        {
            ShowMessage(InfoBarSeverity.Error, "不是鸣潮的安装目录",
                $"所选文件夹中没有 {Xiyin.Core.Game.GameDirectory.StartExeName}，请选择鸣潮的安装目录");
        }
    }

    private void ShowMessage(InfoBarSeverity severity, string title, string text)
    {
        MessageSeverity = severity;
        MessageTitle = title;
        MessageText = text;
        IsMessageOpen = true;
    }
}