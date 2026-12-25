using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.Game;
using Xiyin.Core.Logging;
using Xiyin.Core.Resource;
using Xiyin.Services;

namespace Xiyin.Features.Resource;

// 管理包体：每个包体一行，没装的可以下载，已安装的可以删除；删除进行中不能关闭
public sealed partial class BundleDialog : ContentDialog
{
    private readonly IResourceIndexSource _index = App.Services.GetRequiredService<IResourceIndexSource>();
    private readonly IGameInstallRequests _requests = App.Services.GetRequiredService<IGameInstallRequests>();
    private readonly IGameInstallStore _installs = App.Services.GetRequiredService<IGameInstallStore>();
    private readonly BundleRemover _remover = App.Services.GetRequiredService<BundleRemover>();
    private readonly ResourceTaskMonitor _monitor = App.Services.GetRequiredService<ResourceTaskMonitor>();

    private readonly string _directory;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly ProgressRing _loading = GameDialogs.Loading();
    private readonly TextBlock _status = GameDialogs.Note();
    private readonly InfoBar _message = GameDialogs.Message();

    private List<ResourceBundle> _installed;
    private ResourceRelease? _release;
    private bool _versionMatches;
    private bool _busy;

    // 正在删除的包体
    private string? _removing;

    // 上次删除的结果
    private string _result = "";

    public bool Removed { get; private set; }

    public BundleDialog(GameInstallInfo info)
    {
        _directory = info.Directory;
        _installed = InstalledOf(info);
        Title = "管理包体";
        CloseButtonText = "关闭";

        Content = new StackPanel
        {
            MinWidth = 420,
            Spacing = 8,
            Children = { _loading, _rows, _status, _message },
        };

        Opened += async (_, _) => await LoadAsync();
        Closing += (_, args) => args.Cancel = _busy;
    }

    private static List<ResourceBundle> InstalledOf(GameInstallInfo? info) =>
        info?.Bundles.Where(b => b.Version is not null).ToList() ?? new List<ResourceBundle>();

    private async Task LoadAsync()
    {
        var index = await Task.Run(() => _index.GetAsync());
        _loading.IsActive = false;
        _loading.Visibility = Visibility.Collapsed;
        if (index is null)
        {
            GameDialogs.Show(_message, "未能获取游戏资源信息，请检查网络后重新打开。");
            return;
        }

        _release = index.Current;
        var installed = InstalledPacks.Resolve(_release, _installed);
        _versionMatches = installed is not null
            && installed.Packs.All(p => string.Equals(p.Version, installed.LocalVersionOf(p), StringComparison.OrdinalIgnoreCase));
        Render(_release);
        if (!_versionMatches)
        {
            GameDialogs.Show(_message, "本机游戏不是最新版本，请先更新游戏再添加或删除包体。");
        }
        else if (!_monitor.IsConnected)
        {
            GameDialogs.Show(_message, "后台进程未运行，暂时无法下载。");
        }
    }

    private void Render(ResourceRelease release)
    {
        var free = DiskSpace.FreeBytes(_directory);
        _rows.Children.Clear();
        foreach (var option in GameInstallPlanner.Options(release, _installed))
        {
            _rows.Children.Add(option.Installed ? InstalledRow(release, option) : AvailableRow(option, free));
        }

        var space = free is { } bytes ? $"磁盘剩余 {ResourceText.Size(bytes)}" : "";
        _status.Text = string.Join(" · ", new[] { _result, space }.Where(t => t.Length > 0));
    }

    // ===== 一行 =====

    private Border InstalledRow(ResourceRelease release, BundleOption option)
    {
        if (_removing == option.Name)
        {
            return Row(option, "正在删除…", GameDialogs.Loading());
        }

        var size = ResourceText.Size(GameInstallPlanner.ExclusiveSize(release, option.Name, _installed));
        var isLast = _installed.Count < 2;
        var button = PillButton("删除", "XiyinSmallCardPillButtonStyle");
        button.IsEnabled = _versionMatches && !_busy && !isLast;
        button.Flyout = ConfirmFlyout(option, size);
        return Row(option, isLast ? "已安装 · 至少保留一个" : $"已安装 · 独占约 {size}", button);
    }

    private Border AvailableRow(BundleOption option, long? free)
    {
        var enough = free is not { } bytes || bytes >= option.Size;
        var button = PillButton("下载", "XiyinSmallAccentPillButtonStyle");
        button.IsEnabled = _versionMatches && !_busy && enough && _monitor.IsConnected;
        button.Click += async (_, _) => await DownloadAsync(option);
        return Row(option, $"未安装 · 需下载约 {ResourceText.Size(option.Size)}" + (enough ? "" : " · 磁盘空间不足"), button);
    }

    private static Border Row(BundleOption option, string note, FrameworkElement action)
    {
        action.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(action, 1);
        var grid = new Grid
        {
            ColumnSpacing = 12,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children =
            {
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { new TextBlock { Text = option.DisplayName }, GameDialogs.Note(note) },
                },
                action,
            },
        };
        return new Border
        {
            Style = (Style)Application.Current.Resources["XiyinSurfaceCardStyle"],
            Padding = new Thickness(14, 10, 14, 10),
            Child = grid,
        };
    }

    private static Button PillButton(string text, string style) => new()
    {
        Content = text,
        MinWidth = 72,
        Style = (Style)Application.Current.Resources[style],
    };

    // 点“删除”后在按钮旁边确认，点别处取消
    private Flyout ConfirmFlyout(BundleOption option, string size)
    {
        var confirm = new Button { Content = "确认删除", HorizontalAlignment = HorizontalAlignment.Right };
        var flyout = new Flyout
        {
            Content = new StackPanel
            {
                MaxWidth = 280,
                Spacing = 8,
                Children =
                {
                    GameDialogs.Label($"删除“{option.DisplayName}”？"),
                    GameDialogs.Note($"释放约 {size}。与其他包体共用的文件会保留，再次使用时需要重新下载。"),
                    confirm,
                },
            },
        };
        confirm.Click += async (_, _) =>
        {
            flyout.Hide();
            await RemoveAsync(option);
        };
        return flyout;
    }

    // ===== 操作 =====

    private async Task RemoveAsync(BundleOption option)
    {
        if (_busy || _release is not { } release)
        {
            return;
        }

        if (_monitor.Current is not null)
        {
            GameDialogs.Show(_message, "资源任务正在进行，请在完成或取消后再删除。");
            return;
        }

        _busy = true;
        _removing = option.Name;
        _result = "";
        GameDialogs.Show(_message, null);
        Render(release);
        try
        {
            var result = await Task.Run(() => _remover.RemoveAsync(option.Name));
            Removed = true;
            _result = UninstallText.BundleRemoved(option.DisplayName, result);
        }
        catch (ResourceTaskException e)
        {
            Log.Warning("资源", $"没能删除包体 {option.Name}：{e.Message}");
            GameDialogs.Show(_message, $"未能删除：{ResourceText.Error(e.Error, e.Detail)}。");
        }
        catch (Exception e)
        {
            Log.Error("资源", $"删除包体 {option.Name} 出错", e);
            GameDialogs.Show(_message, "删除失败，请在关于页导出日志并反馈。", InfoBarSeverity.Error);
        }
        finally
        {
            _busy = false;
            _removing = null;
        }

        _installed = InstalledOf(_installs.Get());
        Render(release);
    }

    // 开始后关闭对话框，进度显示在资源管理页
    private async Task DownloadAsync(BundleOption option)
    {
        if (_busy || _release is not { } release)
        {
            return;
        }

        _busy = true;
        Render(release);
        _requests.Set(new GameInstallRequest(_directory, new List<string> { option.Name }));
        var started = await _monitor.StartAsync(ResourceOperation.Install, null);
        _busy = false;
        if (started)
        {
            Hide();
            return;
        }

        GameDialogs.Show(_message, "未能开始下载：已有任务正在进行，或后台进程未响应。");
        Render(release);
    }
}
