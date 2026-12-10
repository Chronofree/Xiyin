using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;
using Xiyin.Core.Common;
using Xiyin.Core.Game;
using Xiyin.Core.Screenshot;
using Xiyin.Services;

namespace Xiyin.Features.Screenshot;

public sealed partial class ScreenshotViewModel(
    IScreenshotScanner scanner,
    IGameLocator locator,
    IFolderPicker folderPicker,
    ThumbnailService thumbnails,
    TimeProvider time) : ObservableObject
{
    private DispatcherQueue? _dispatcher;
    private ScreenshotFolderWatcher? _watcher;
    private string? _watchedFolder;
    private string? _folder;
    private LoadingGate? _loadingGate;
    private IReadOnlyList<ScreenshotItem> _items = Array.Empty<ScreenshotItem>();
    private Dictionary<string, ScreenshotTile> _tiles = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler<Notice>? NoticeRaised;

    public event EventHandler? ViewerItemRemoved;

    private LoadingGate Loading => _loadingGate ??= new LoadingGate(time);

    // ===== 页面内容 =====

    [ObservableProperty]
    public partial string ContentStateName { get; set; } = "";

    [ObservableProperty]
    public partial string SummaryText { get; set; } = "";

    [ObservableProperty]
    public partial string ErrorText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand))]
    public partial bool HasFolder { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ScreenshotGroupItem> Groups { get; set; } = Array.Empty<ScreenshotGroupItem>();

    // ===== 大图 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewerOpen))]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand), nameof(ShowInFolderCommand), nameof(OpenExternalCommand))]
    public partial ScreenshotTile? ViewerTile { get; set; }

    public bool IsViewerOpen => ViewerTile is not null;

    [ObservableProperty]
    public partial string ViewerTimeText { get; set; } = "";

    [ObservableProperty]
    public partial string ViewerPositionText { get; set; } = "";

    [ObservableProperty]
    public partial bool CanGoPrevious { get; set; }

    [ObservableProperty]
    public partial bool CanGoNext { get; set; }

    // ===== 页面进入与离开 =====

    public void Activate()
    {
        if (_dispatcher is not null)
        {
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _ = ReloadAsync();
    }

    public void Deactivate()
    {
        Loading.Invalidate();
        StopWatching();
        _dispatcher = null;
        ViewerTile = null;
    }

    // ===== 读取 =====

    public async Task ReloadAsync(bool showLoading = true)
    {
        var version = Loading.Begin();
        var scan = Task.Run(() => scanner.Scan());

        if (showLoading)
        {
            await Loading.ShowLoadingIfSlowAsync(version, scan, () => ContentStateName = "Loading");
        }

        ScreenshotScanResult result;
        try
        {
            result = await scan;
        }
        catch (Exception e)
        {
            if (Loading.IsCurrent(version) && _dispatcher is not null)
            {
                ErrorText = e.Message;
                ContentStateName = "Error";
            }

            return;
        }

        if (!Loading.IsCurrent(version) || _dispatcher is null)
        {
            return;
        }

        Apply(result);
    }

    private void Apply(ScreenshotScanResult result)
    {
        var found = result.Status == ScreenshotScanStatus.Ok;
        _folder = found ? result.Folder : null;
        HasFolder = found;
        Watch(_folder);

        if (result.Status == ScreenshotScanStatus.NoGameDirectory)
        {
            SetItems(Array.Empty<ScreenshotItem>());
            ContentStateName = "NoGame";
            return;
        }

        SetItems(result.Items);
        if (found)
        {
            thumbnails.CleanUp(result.Items);
        }

        ContentStateName = result.Items.Count == 0 ? "Empty" : "Ready";
    }

    private void SetItems(IReadOnlyList<ScreenshotItem> items)
    {
        var zone = time.LocalTimeZone;
        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        SummaryText = ScreenshotText.Summary(items, zone, today);

        // 列表没变时不重建，避免格子闪一下
        if (_items.SequenceEqual(items))
        {
            return;
        }

        var tiles = new Dictionary<string, ScreenshotTile>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            tiles[item.FilePath] = _tiles.TryGetValue(item.FilePath, out var old) && old.Item == item
                ? old
                : new ScreenshotTile(item, ScreenshotText.TileTime(item, zone));
        }

        _items = items;
        _tiles = tiles;
        Groups = ScreenshotGroups.Build(items, zone, today)
            .Select(group => new ScreenshotGroupItem(group.Title, group.Items.Select(item => tiles[item.FilePath]).ToList()))
            .ToList();

        RefreshViewer();
    }

    // ===== 监视截图文件夹 =====

    private void Watch(string? folder)
    {
        if (string.Equals(folder, _watchedFolder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        StopWatching();
        if (folder is null)
        {
            return;
        }

        var watcher = new ScreenshotFolderWatcher(folder);
        watcher.Changed += OnFolderChanged;
        _watcher = watcher;
        _watchedFolder = folder;
    }

    private void StopWatching()
    {
        if (_watcher is { } watcher)
        {
            watcher.Changed -= OnFolderChanged;
            watcher.Dispose();
        }

        _watcher = null;
        _watchedFolder = null;
    }

    private void OnFolderChanged(object? sender, EventArgs e)
    {
        var dispatcher = _dispatcher;
        dispatcher?.TryEnqueue(() => _ = ReloadAsync(showLoading: false));
    }

    // ===== 大图 =====

    public void OpenViewer(ScreenshotTile tile)
    {
        ViewerTile = tile;
        UpdateViewerText();
    }

    public ScreenshotTile? Step(int step)
    {
        if (ViewerTile is not { } tile
            || ScreenshotNavigator.Neighbor(_items, tile.Item.FilePath, step) is not { } next
            || !_tiles.TryGetValue(next.FilePath, out var nextTile))
        {
            return null;
        }

        ViewerTile = nextTile;
        UpdateViewerText();
        return nextTile;
    }

    public void CloseViewer() => ViewerTile = null;

    public (int Group, int Index) Locate(ScreenshotTile tile)
    {
        for (var g = 0; g < Groups.Count; g++)
        {
            var tiles = Groups[g].Tiles;
            for (var i = 0; i < tiles.Count; i++)
            {
                if (string.Equals(tiles[i].Item.FilePath, tile.Item.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    return (g, i);
                }
            }
        }

        return (-1, -1);
    }

    private void RefreshViewer()
    {
        if (ViewerTile is not { } tile)
        {
            return;
        }

        if (!_tiles.TryGetValue(tile.Item.FilePath, out var current))
        {
            ViewerTile = null;
            ViewerItemRemoved?.Invoke(this, EventArgs.Empty);
            return;
        }

        ViewerTile = current;
        UpdateViewerText();
    }

    private void UpdateViewerText()
    {
        if (ViewerTile is not { } tile)
        {
            return;
        }

        var index = ScreenshotNavigator.IndexOf(_items, tile.Item.FilePath);
        ViewerTimeText = ScreenshotText.TakenTime(tile.Item, time.LocalTimeZone);
        ViewerPositionText = ScreenshotText.Position(index, _items.Count);
        CanGoPrevious = index > 0;
        CanGoNext = index >= 0 && index < _items.Count - 1;
    }

    // ===== 操作 =====

    [RelayCommand]
    private Task RetryAsync() => ReloadAsync();

    [RelayCommand]
    private async Task ChooseGameDirectoryAsync()
    {
        var selected = await folderPicker.PickFolderAsync();
        if (selected is null)
        {
            return;
        }

        if (locator.SetFromUserSelection(selected) is { } directory)
        {
            Notify(LaunchMessages.DirectoryFound(directory));
            await ReloadAsync();
        }
        else
        {
            Notify(LaunchMessages.DirectoryInvalid());
        }
    }

    [RelayCommand(CanExecute = nameof(HasFolder))]
    private void OpenFolder()
    {
        if (_folder is { } folder)
        {
            Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
    }

    [RelayCommand(CanExecute = nameof(IsViewerOpen))]
    private void ShowInFolder()
    {
        if (ViewerTile is { } tile)
        {
            Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{tile.Item.FilePath}\"",
                UseShellExecute = false,
            });
        }
    }

    [RelayCommand(CanExecute = nameof(IsViewerOpen))]
    private void OpenExternal()
    {
        if (ViewerTile is { } tile)
        {
            Start(new ProcessStartInfo { FileName = tile.Item.FilePath, UseShellExecute = true });
        }
    }

    [RelayCommand(CanExecute = nameof(IsViewerOpen))]
    private async Task CopyAsync()
    {
        if (ViewerTile is not { } tile)
        {
            return;
        }

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(tile.Item.FilePath);
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetBitmap(RandomAccessStreamReference.CreateFromFile(file));
            package.SetStorageItems(new IStorageItem[] { file });
            Clipboard.SetContent(package);
            Clipboard.Flush();
            Notify(new Notice(NoticeKind.Success, "已复制图片", ""));
        }
        catch (Exception e)
        {
            Notify(new Notice(NoticeKind.Error, "复制失败", e.Message));
        }
    }

    private void Start(ProcessStartInfo info)
    {
        try
        {
            Process.Start(info)?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Notify(new Notice(NoticeKind.Error, "无法打开", e.Message));
        }
    }

    private void Notify(Notice notice) => NoticeRaised?.Invoke(this, notice);
}