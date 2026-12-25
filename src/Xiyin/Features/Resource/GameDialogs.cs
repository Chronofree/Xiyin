using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Controls;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Services;

namespace Xiyin.Features.Resource;

// 安装游戏、管理包体（BundleDialog.cs）、卸载游戏的对话框；资源管理页和主页共用
public static class GameDialogs
{
    // 开始了安装任务时返回 true
    public static async Task<bool> InstallAsync(XamlRoot root, ElementTheme theme)
    {
        var dialog = new InstallGameDialog();
        return await ShowAsync(dialog, root, theme) && dialog.Started;
    }

    // 删除过包体时返回 true
    public static async Task<bool> ManageBundlesAsync(XamlRoot root, ElementTheme theme, GameInstallInfo info)
    {
        var dialog = new BundleDialog(info);
        await ShowAsync(dialog, root, theme);
        return dialog.Removed;
    }

    // 预下载、更新前选模式；没有精简大小时不弹框，直接用全量；取消时返回 null
    public static async Task<ResourceMode?> ChooseModeAsync(
        XamlRoot root, ElementTheme theme, ResourceOperation operation, ResourceCheckResult check, long? freeBytes)
    {
        if (check.Minimal is null)
        {
            return ResourceMode.Full;
        }

        var dialog = new ResourceModeDialog(operation, check, freeBytes);
        return await ShowAsync(dialog, root, theme) ? dialog.Mode : null;
    }

    // 卸载完成时返回结果；被拦下或取消时为 null
    public static async Task<UninstallResult?> UninstallAsync(XamlRoot root, ElementTheme theme, string directory)
    {
        var service = App.Services.GetRequiredService<GameUninstallService>();
        var taskRunning = App.Services.GetRequiredService<ResourceTaskMonitor>().Current is not null;
        var block = await Task.Run(() => service.Check(directory, taskRunning));
        if (UninstallText.Blocked(block) is { } reason)
        {
            await ShowAsync(new ContentDialog { Title = "不能卸载", Content = reason, CloseButtonText = "确定" }, root, theme);
            return null;
        }

        var dialog = new UninstallGameDialog(directory, service);
        return await ShowAsync(dialog, root, theme) ? dialog.Result : null;
    }

    private static async Task<bool> ShowAsync(ContentDialog dialog, XamlRoot root, ElementTheme theme) =>
        await Dialogs.ShowAsync(dialog, root, theme, "资源") == ContentDialogResult.Primary;

    internal static TextBlock Label(string text) => new() { Text = text, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };

    internal static TextBlock Note(string text = "") => new()
    {
        Text = text,
        Style = (Style)Application.Current.Resources["XiyinLabelStyle"],
        TextWrapping = TextWrapping.Wrap,
    };

    internal static InfoBar Message() => new() { IsClosable = false, IsOpen = false };

    internal static void Show(InfoBar bar, string? text, InfoBarSeverity severity = InfoBarSeverity.Warning)
    {
        bar.Message = text ?? "";
        bar.Severity = severity;
        bar.IsOpen = text is not null;
    }

    internal static ProgressRing Loading() => new() { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left };
}

// 安装游戏：选位置和包体，交给后台进程下载
public sealed partial class InstallGameDialog : ContentDialog
{
    private readonly IResourceIndexSource _index = App.Services.GetRequiredService<IResourceIndexSource>();
    private readonly IGameInstallRequests _requests = App.Services.GetRequiredService<IGameInstallRequests>();
    private readonly IFolderPicker _picker = App.Services.GetRequiredService<IFolderPicker>();
    private readonly ResourceTaskMonitor _monitor = App.Services.GetRequiredService<ResourceTaskMonitor>();

    private readonly TextBox _path = new() { IsReadOnly = true, PlaceholderText = "选择文件夹" };
    private readonly CheckBox _subfolder = new() { IsChecked = true, Content = $"在所选文件夹中新建“{GameDirectory.GameFolderName}”" };
    private readonly TextBlock _target = GameDialogs.Note();
    private readonly StackPanel _bundles = new() { Spacing = 2 };
    private readonly ProgressRing _loading = GameDialogs.Loading();
    private readonly TextBlock _space = GameDialogs.Note();
    private readonly InfoBar _message = GameDialogs.Message();
    private readonly List<(CheckBox Box, BundleOption Option)> _options = [];

    private ResourceRelease? _release;
    private GameInstallRequest? _pending;
    private string? _picked;
    private string? _resolved;
    private List<string> _selected = [];

    public bool Started { get; private set; }

    public InstallGameDialog()
    {
        Title = "安装游戏";
        PrimaryButtonText = "开始安装";
        CloseButtonText = "取消";
        DefaultButton = ContentDialogButton.Primary;
        IsPrimaryButtonEnabled = false;

        var browse = new Button { Content = "浏览…" };
        browse.Click += async (_, _) => await BrowseAsync();
        var pathRow = new Grid { ColumnSpacing = 8 };
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pathRow.Children.Add(_path);
        Grid.SetColumn(browse, 1);
        pathRow.Children.Add(browse);
        _subfolder.Click += (_, _) => Update();

        Content = new StackPanel
        {
            MinWidth = 420,
            Spacing = 8,
            Children =
            {
                GameDialogs.Label("安装位置"),
                pathRow,
                _subfolder,
                _target,
                new Border { Height = 4 },
                GameDialogs.Label("包体"),
                _loading,
                _bundles,
                _space,
                _message,
            },
        };

        Opened += async (_, _) => await LoadAsync();
        PrimaryButtonClick += OnPrimaryButtonClick;
    }

    private async Task LoadAsync()
    {
        _pending = _requests.Get();
        var index = await Task.Run(() => _index.GetAsync());
        _loading.IsActive = false;
        _loading.Visibility = Visibility.Collapsed;
        if (index is null)
        {
            GameDialogs.Show(_message, "未能获取游戏资源信息，请检查网络后重新打开。");
            return;
        }

        _release = index.Current;
        foreach (var option in GameInstallPlanner.Options(_release, []))
        {
            var box = new CheckBox { Content = $"{option.DisplayName} · 约 {ResourceText.Size(option.Size)}" };
            box.Click += (_, _) => Update();
            _options.Add((box, option));
            _bundles.Children.Add(box);
        }

        // 上次没装完：默认接着装
        if (_pending is not null)
        {
            _picked = _pending.Directory;
            _path.Text = _picked;
            _subfolder.IsChecked = false;
        }

        foreach (var (box, option) in _options)
        {
            box.IsChecked = _pending is null
                ? option == _options[0].Option
                : _pending.Bundles.Contains(option.Name, StringComparer.OrdinalIgnoreCase);
        }

        Update();
    }

    private async Task BrowseAsync()
    {
        if (await _picker.PickFolderAsync() is { } folder)
        {
            _picked = folder;
            _path.Text = folder;
            Update();
        }
    }

    private void Update()
    {
        _selected = _options.Where(o => o.Box.IsChecked == true).Select(o => o.Option.Name).ToList();
        _resolved = _picked is null ? null : InstallTarget.Resolve(_picked, _subfolder.IsChecked == true);
        var status = _resolved is null ? (InstallTargetStatus?)null : InstallTarget.Check(_resolved, _pending);
        _target.Text = _resolved is null ? "" : $"将安装到 {_resolved}";

        var need = _release is null ? 0 : GameInstallPlanner.DownloadSize(_release, _selected, []);
        var free = _resolved is null ? null : DiskSpace.FreeBytes(_resolved);
        _space.Text = _release is null || _selected.Count == 0 ? ""
            : free is { } bytes ? $"需要约 {ResourceText.Size(need)} · 磁盘剩余 {ResourceText.Size(bytes)}"
            : $"需要约 {ResourceText.Size(need)}";

        var resume = status == InstallTargetStatus.Resume;
        var problem = status switch
        {
            InstallTargetStatus.Invalid => "不能安装在磁盘根目录，请选择或新建文件夹。",
            InstallTargetStatus.NotEmpty => "该文件夹中已有其他文件，请选择空文件夹，或勾选新建子文件夹。",
            InstallTargetStatus.ExistingGame => "该位置已安装游戏，可通过“选择已安装的游戏”直接使用。",
            _ => null,
        };
        if (problem is null && !resume && free is { } space && space < need)
        {
            problem = "磁盘空间不足，请选择其他磁盘。";
        }

        if (problem is null && !_monitor.IsConnected)
        {
            problem = "后台进程未运行，请稍后重试。";
        }

        if (_release is not null)
        {
            GameDialogs.Show(_message, problem ?? (resume ? "检测到上次未完成的安装，将继续下载。" : null),
                problem is null ? InfoBarSeverity.Informational : InfoBarSeverity.Warning);
        }

        PrimaryButtonText = resume ? "继续安装" : "开始安装";
        IsPrimaryButtonEnabled = _release is not null
            && _selected.Count > 0
            && problem is null
            && status is InstallTargetStatus.Ok or InstallTargetStatus.Resume;
    }

    private async void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            _requests.Set(new GameInstallRequest(_resolved!, _selected));
            Started = await _monitor.StartAsync(ResourceOperation.Install, null);
            if (!Started)
            {
                args.Cancel = true;
                GameDialogs.Show(_message, "未能开始安装：已有任务正在进行，或后台进程未响应。");
            }
        }
        finally
        {
            deferral.Complete();
        }
    }
}

// 卸载游戏：默认保留 Client\Saved；删除进行中不能关闭
public sealed partial class UninstallGameDialog : ContentDialog
{
    private readonly string _directory;
    private readonly GameUninstallService _service;
    private readonly CheckBox _keep = new() { IsChecked = true, Content = "保留截图、游戏设置和日志（Client\\Saved）" };
    private readonly TextBlock _size = GameDialogs.Note("正在计算可释放的空间…");
    private readonly ProgressRing _working = GameDialogs.Loading();
    private int _measureVersion;
    private bool _busy;

    public UninstallResult? Result { get; private set; }

    public UninstallGameDialog(string directory, GameUninstallService service)
    {
        _directory = directory;
        _service = service;
        Title = "卸载游戏";
        PrimaryButtonText = "卸载";
        CloseButtonText = "取消";
        DefaultButton = ContentDialogButton.Close;
        _working.IsActive = false;
        _working.Visibility = Visibility.Collapsed;
        _keep.Click += async (_, _) => await MeasureAsync();

        Content = new StackPanel
        {
            MaxWidth = 460,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "将删除以下文件夹中的游戏文件，删除后无法恢复。", TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = directory, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                _keep,
                _size,
                _working,
            },
        };

        Opened += async (_, _) => await MeasureAsync();
        Closing += (_, args) => args.Cancel = _busy;
        PrimaryButtonClick += OnPrimaryButtonClick;
    }

    private async Task MeasureAsync()
    {
        var version = ++_measureVersion;
        var keep = _keep.IsChecked == true;
        _size.Text = "正在计算可释放的空间…";
        var bytes = await Task.Run(() => GameUninstaller.Measure(_directory, keep));
        if (version == _measureVersion && !_busy)
        {
            _size.Text = $"可释放约 {ResourceText.Size(bytes)}";
        }
    }

    private async void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var deferral = args.GetDeferral();
        _busy = true;
        IsPrimaryButtonEnabled = false;
        _keep.IsEnabled = false;
        _size.Text = "正在卸载…";
        _working.IsActive = true;
        _working.Visibility = Visibility.Visible;
        try
        {
            var keep = _keep.IsChecked == true;
            Result = await Task.Run(() => _service.Uninstall(_directory, keep));
        }
        finally
        {
            _busy = false;
            deferral.Complete();
        }
    }
}
