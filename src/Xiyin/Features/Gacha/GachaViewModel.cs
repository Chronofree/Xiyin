using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Xiyin.Core.Common;
using Xiyin.Core.Community;
using Xiyin.Core.Gacha;
using Xiyin.Core.Game;
using Xiyin.Services;

namespace Xiyin.Features.Gacha;

public sealed partial class GachaViewModel(
    IGachaRecordStore store,
    IGachaCatalogProvider catalogProvider,
    IGachaSettings settings,
    IGachaUpdater updater,
    IGameWatcher watcher,
    IGachaTransfer transfer,
    IGachaFilePicker filePicker,
    IGachaIconSource iconSource,
    CommunityImageCache images,
    TimeProvider time) : ObservableObject
{
    private const int IconDecodeWidth = 128;

    // 已加载的图标，切换卡池时直接用
    private readonly Dictionary<string, (ImageSource Image, GachaIconShape Shape)> _icons = [];

    private DispatcherQueue? _dispatcher;
    private LoadingGate? _loadingGate;
    private IReadOnlyList<string> _playerIds = [];
    private IReadOnlyList<GachaPoolStats> _allStats = [];
    private IReadOnlyList<GachaPoolStats> _shownStats = [];
    private int? _selectedPoolType;
    private IReadOnlyList<GachaRecordRow> _allRows = [];
    private IReadOnlyList<int?> _poolFilterTypes = [];
    private GachaRecordFilter _filter = GachaRecordFilter.Default;

    public event EventHandler<Notice>? NoticeRaised;

    // 提示条出现时触发
    public event EventHandler<Notice>? BannerRaised;

    // 选中的卡池和详情都换好之后触发，页面这时播放动画
    public event EventHandler? DetailShown;

    private GachaCatalog Catalog => catalogProvider.Catalog;

    private LoadingGate Loading => _loadingGate ??= new LoadingGate(time);

    // ===== 页面状态：Loading / Empty / Error / Ready =====

    [ObservableProperty]
    public partial string ContentStateName { get; set; } = "";

    [ObservableProperty]
    public partial string ErrorText { get; set; } = "";

    // ===== 账号 =====

    [ObservableProperty]
    public partial IReadOnlyList<string> PlayerLabels { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExportOrDelete))]
    public partial int SelectedPlayerIndex { get; set; } = -1;

    [ObservableProperty]
    public partial bool HasMultiplePlayers { get; set; }

    [ObservableProperty]
    public partial bool HasSinglePlayer { get; set; }

    [ObservableProperty]
    public partial string SinglePlayerText { get; set; } = "";

    // ===== 卡池与详情 =====

    [ObservableProperty]
    public partial bool ShowBeginnerPools { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BeginnerMenuText))]
    public partial bool HasBeginnerPools { get; set; }

    public string BeginnerMenuText => HasBeginnerPools ? "显示新手卡池" : "显示新手卡池（最近没有记录）";

    // 当前卡池是否不计第一个五星，每个 UID 的每个卡池分别设置
    [ObservableProperty]
    public partial bool SkipFirstFiveStar { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<PoolCardItem> Pools { get; set; } = [];

    [ObservableProperty]
    public partial bool ShowHiddenHint { get; set; }

    [ObservableProperty]
    public partial bool HasDetail { get; set; }

    [ObservableProperty]
    public partial string DetailTitle { get; set; } = "";

    [ObservableProperty]
    public partial string DetailRange { get; set; } = "";

    [ObservableProperty]
    public partial string TotalText { get; set; } = GachaText.None;

    [ObservableProperty]
    public partial string FiveStarCountText { get; set; } = GachaText.None;

    [ObservableProperty]
    public partial string AverageText { get; set; } = GachaText.None;

    [ObservableProperty]
    public partial bool ShowFiftyFifty { get; set; }

    [ObservableProperty]
    public partial string UpAverageText { get; set; } = GachaText.None;

    [ObservableProperty]
    public partial string WinRateText { get; set; } = GachaText.None;

    [ObservableProperty]
    public partial string WinRateTooltip { get; set; } = "";

    [ObservableProperty]
    public partial string FourStarText { get; set; } = GachaText.None;

    [ObservableProperty]
    public partial IReadOnlyList<FiveStarRow> FiveStarRows { get; set; } = [];

    // ===== 总览 / 记录表 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverview))]
    public partial bool IsRecordTable { get; set; }

    public bool IsOverview => !IsRecordTable;

    [ObservableProperty]
    public partial IReadOnlyList<string> PoolFilterLabels { get; set; } = [];

    [ObservableProperty]
    public partial int PoolFilterIndex { get; set; } = -1;

    [ObservableProperty]
    public partial bool ShowFiveStar { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowFourStar { get; set; } = true;

    [ObservableProperty]
    public partial IReadOnlyList<RecordRowItem> RecordRows { get; set; } = [];

    [ObservableProperty]
    public partial string RecordCountText { get; set; } = "";

    [ObservableProperty]
    public partial bool HasNoRecordRows { get; set; }

    // ===== 拉取进度 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(UpdateButtonText), nameof(CanExportOrDelete))]
    [NotifyCanExecuteChangedFor(nameof(UpdateCommand))]
    public partial bool IsUpdating { get; set; }

    public bool IsIdle => !IsUpdating;

    public string UpdateButtonText => IsUpdating ? "正在获取" : "更新记录";

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = "";

    // ===== 提示条：出错和需要操作的情况 =====

    [ObservableProperty]
    public partial bool BannerVisible { get; set; }

    [ObservableProperty]
    public partial string BannerTitle { get; set; } = "";

    [ObservableProperty]
    public partial string BannerText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsBannerError { get; set; }

    [ObservableProperty]
    public partial bool HasBannerAction { get; set; }

    public bool IsGameRunning => watcher.State != GameRunState.NotRunning;

    // ===== 导入、导出、删除 =====

    public bool CanExportOrDelete => IsIdle && SelectedPlayerIndex >= 0;

    public string CurrentPlayerLabel =>
        SelectedPlayerIndex >= 0 && SelectedPlayerIndex < PlayerLabels.Count ? PlayerLabels[SelectedPlayerIndex] : "";

    public int CurrentRecordCount => _allRows.Count;

    private string? CurrentPlayerId =>
        SelectedPlayerIndex >= 0 && SelectedPlayerIndex < _playerIds.Count ? _playerIds[SelectedPlayerIndex] : null;

    // 导入成功后切到文件里的账号
    public async Task ImportAsync()
    {
        if (await filePicker.PickImportFileAsync() is not { } path)
        {
            return;
        }

        var outcome = await Task.Run(() => transfer.Import(path));
        ShowNotice(GachaMessages.For(outcome), withAction: false);

        if (outcome.Kind == GachaImportKind.Imported && outcome.Players.Count > 0)
        {
            settings.SetSelectedPlayer(outcome.Players[0].PlayerId);
            _selectedPoolType = null;
            await ReloadAsync();
        }
    }

    public async Task ExportAsync()
    {
        if (CurrentPlayerId is not { } playerId
            || await filePicker.PickExportFileAsync(transfer.SuggestedFileName(playerId)) is not { } path)
        {
            return;
        }

        var outcome = await Task.Run(() => transfer.Export(playerId, path));
        ShowNotice(GachaMessages.For(outcome), withAction: false);
    }

    public async Task DeleteCurrentPlayerAsync()
    {
        if (CurrentPlayerId is not { } playerId)
        {
            return;
        }

        try
        {
            var outcome = await Task.Run(() => transfer.DeletePlayer(playerId));
            ShowNotice(GachaMessages.For(outcome), withAction: false);
        }
        catch (Exception e)
        {
            ShowBanner(new Notice(NoticeKind.Error, "删除失败", e.Message), withAction: false);
        }

        _selectedPoolType = null;
        await ReloadAsync();
    }

    // ===== 页面进入与离开 =====

    public void Activate()
    {
        if (_dispatcher is not null)
        {
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        updater.StateChanged += OnUpdaterStateChanged;

        ShowBeginnerPools = settings.GetShowBeginnerPools();
        if (catalogProvider.OverrideInvalid)
        {
            ShowBanner(GachaMessages.CatalogInvalid(), withAction: false);
        }

        ApplyUpdaterState();
        _ = ReloadAsync();
    }

    public void Deactivate()
    {
        updater.StateChanged -= OnUpdaterStateChanged;
        _dispatcher = null;
    }

    private void OnUpdaterStateChanged(object? sender, EventArgs e) => _dispatcher?.TryEnqueue(ApplyUpdaterState);

    // ===== 获取记录 =====

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Update()
    {
        HideBanner();
        _ = updater.UpdateAsync();
    }

    public void UpdateWithLinkText(string text)
    {
        var link = GachaLinkParser.FindLast(text) ?? GachaLinkParser.Parse(text.Trim());
        if (link is null)
        {
            ShowBanner(GachaMessages.LinkInvalid(), withAction: false);
            return;
        }

        HideBanner();
        _ = updater.UpdateAsync(link);
    }

    public void EnableLogging() => ShowNotice(GachaMessages.For(updater.EnableLogging()), withAction: false);

    [RelayCommand]
    private void DismissBanner() => HideBanner();

    private void ApplyUpdaterState()
    {
        if (_dispatcher is null)
        {
            return;
        }

        IsUpdating = updater.IsRunning;
        var done = updater.CompletedPools;
        ProgressValue = done ?? 0;
        ProgressText = GachaText.Progress(done, Catalog);

        if (!IsUpdating && updater.TakeOutcome() is { } outcome)
        {
            ShowNotice(
                GachaMessages.For(outcome, Catalog),
                withAction: outcome.Kind == GachaUpdateKind.LoggingDisabled,
                transient: GachaMessages.IsTransient(outcome));
            if (outcome.Sync is { Succeeded: true } sync)
            {
                settings.SetSelectedPlayer(sync.PlayerId);
                _ = ReloadAsync();
            }
        }
    }

    private void ShowNotice(Notice notice, bool withAction, bool transient = false)
    {
        if (transient || notice.Kind is NoticeKind.Success or NoticeKind.Info)
        {
            HideBanner();
            NoticeRaised?.Invoke(this, notice);
        }
        else
        {
            ShowBanner(notice, withAction);
        }
    }

    private void ShowBanner(Notice notice, bool withAction)
    {
        BannerTitle = notice.Title;
        BannerText = notice.Text;
        IsBannerError = notice.Kind == NoticeKind.Error;
        HasBannerAction = withAction;
        BannerVisible = true;
        BannerRaised?.Invoke(this, notice);
    }

    private void HideBanner() => BannerVisible = false;

    // ===== 账号与卡池 =====

    public void SelectPlayer(int index)
    {
        if (index < 0 || index >= _playerIds.Count || index == SelectedPlayerIndex)
        {
            return;
        }

        settings.SetSelectedPlayer(_playerIds[index]);
        _selectedPoolType = null;
        _ = ReloadAsync();
    }

    public void SetShowBeginnerPools(bool show)
    {
        ShowBeginnerPools = show;
        settings.SetShowBeginnerPools(show);
        ApplyStats();
    }

    public void SetSkipFirstFiveStar(bool skip)
    {
        if (CurrentPlayerId is not { } playerId || _selectedPoolType is not { } poolType || skip == SkipFirstFiveStar)
        {
            return;
        }

        SkipFirstFiveStar = skip;
        settings.SetSkipFirstFiveStar(playerId, poolType, skip);
        _ = ReloadAsync();
    }

    public void SelectPool(PoolCardItem item)
    {
        if (item.IsSelected)
        {
            return;
        }

        _selectedPoolType = item.Type;
        ApplySelection();
    }

    // ===== 记录表 =====

    public void SetView(bool recordTable) => IsRecordTable = recordTable;

    public void SetPoolFilter(int index)
    {
        if (index < 0 || index >= _poolFilterTypes.Count || _poolFilterTypes[index] == _filter.PoolType)
        {
            return;
        }

        _filter = _filter with { PoolType = _poolFilterTypes[index] };
        ApplyRecords();
    }

    public void SetRankFilter(int rank, bool show)
    {
        _filter = rank == 5
            ? _filter with { FiveStar = show }
            : _filter with { FourStar = show };

        ShowFiveStar = _filter.FiveStar;
        ShowFourStar = _filter.FourStar;
        ApplyRecords();
    }

    // ===== 读取与显示 =====

    public async Task ReloadAsync()
    {
        var version = Loading.Begin();
        var savedPlayer = settings.GetSelectedPlayer();
        var load = Task.Run(() => Load(savedPlayer));

        await Loading.ShowLoadingIfSlowAsync(version, load, () => ContentStateName = "Loading");

        LoadResult result;
        try
        {
            result = await load;
        }
        catch (Exception e)
        {
            if (Loading.IsCurrent(version))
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

        _playerIds = result.PlayerIds;
        PlayerLabels = result.PlayerIds.Select(id => $"UID {GachaText.MaskUid(id)}").ToList();
        SelectedPlayerIndex = -1;
        SelectedPlayerIndex = result.Player is null ? -1 : _playerIds.ToList().IndexOf(result.Player);
        HasMultiplePlayers = _playerIds.Count > 1;
        HasSinglePlayer = _playerIds.Count == 1;
        SinglePlayerText = HasSinglePlayer ? PlayerLabels[0] : "";

        _allStats = result.Stats;
        _allRows = result.Rows;
        ApplyStats();
        ContentStateName = _allStats.Count == 0 ? "Empty" : "Ready";
    }

    private LoadResult Load(string? savedPlayer)
    {
        var ids = store.GetPlayerIds();
        var player = GachaSettings.ChoosePlayer(ids, savedPlayer);
        IReadOnlyList<GachaRecord> records = player is null ? [] : store.GetAll(player);
        Func<int, bool>? skipFirst = player is null ? null : type => settings.GetSkipFirstFiveStar(player, type);
        return new LoadResult(ids, player, GachaStats.ComputeAll(Catalog, records, skipFirst), GachaRecordTable.Build(records));
    }

    private void ApplyStats()
    {
        HasBeginnerPools = _allStats.Any(s => s.Pool.Beginner);
        _shownStats = GachaPoolOrder.Arrange(_allStats, ShowBeginnerPools);
        ShowHiddenHint = _shownStats.Count == 0 && _allStats.Count > 0;

        if (_selectedPoolType is not { } type || _shownStats.All(s => s.Pool.Type != type))
        {
            _selectedPoolType = _shownStats.FirstOrDefault()?.Pool.Type;
        }

        Pools = _shownStats.Select(s => new PoolCardItem(s, SelectPool)).ToList();
        ApplySelection();
        ApplyPoolFilterOptions();
        ApplyRecords();
    }

    private void ApplyPoolFilterOptions()
    {
        _poolFilterTypes = _shownStats.Select(s => (int?)s.Pool.Type).Prepend(null).ToList();
        if (!_poolFilterTypes.Contains(_filter.PoolType))
        {
            _filter = _filter with { PoolType = null };
        }

        PoolFilterLabels = _shownStats.Select(s => s.Pool.Name).Prepend("全部卡池").ToList();
        PoolFilterIndex = -1;
        PoolFilterIndex = _poolFilterTypes.ToList().IndexOf(_filter.PoolType);
    }

    private void ApplyRecords()
    {
        var shown = _shownStats.Select(s => s.Pool.Type).ToHashSet();
        var items = _allRows
            .Where(r => shown.Contains(r.Record.PoolType) && _filter.Matches(r.Record))
            .Select(r => new RecordRowItem(r, Catalog.Find(r.Record.PoolType).Name))
            .ToList();

        RecordRows = items;
        RecordCountText = GachaText.RecordCount(items.Count);
        HasNoRecordRows = items.Count == 0;
    }

    private void ApplySelection()
    {
        foreach (var item in Pools)
        {
            item.IsSelected = item.Type == _selectedPoolType;
        }

        var stats = _shownStats.FirstOrDefault(s => s.Pool.Type == _selectedPoolType);
        HasDetail = stats is not null;
        if (stats is null)
        {
            FiveStarRows = [];
            return;
        }

        SkipFirstFiveStar = stats.SkipsFirstFiveStar;
        DetailTitle = stats.Pool.Name;
        DetailRange = GachaText.DateRange(stats.FirstTime, stats.LastTime);
        TotalText = GachaText.Count(stats.Total);
        FiveStarCountText = GachaText.Count(stats.FiveStarCount);
        FourStarText = GachaText.Count(stats.FourStarCount);
        AverageText = GachaText.Average(stats.AveragePullsPerFiveStar);
        ShowFiftyFifty = stats.Pool.FiftyFifty;
        UpAverageText = GachaText.Average(stats.AveragePullsPerUp);
        WinRateText = GachaText.WinRate(stats.FiftyFiftyWon, stats.FiftyFiftyLost);
        WinRateTooltip = GachaText.WinRateDetail(stats.FiftyFiftyWon, stats.FiftyFiftyLost);
        FiveStarRows = FiveStarRow.Build(stats, DateTimeOffset.Now, FiveStarRows);
        LoadIcons(FiveStarRows);
        DetailShown?.Invoke(this, EventArgs.Empty);
    }

    private void LoadIcons(IEnumerable<FiveStarRow> rows)
    {
        foreach (var row in rows.Where(r => r.IsFiveStar))
        {
            if (_icons.TryGetValue(IconKey(row), out var icon))
            {
                row.SetIcon(icon.Image, icon.Shape);
            }
            else
            {
                _ = LoadIconAsync(row);
            }
        }
    }

    // 找不到或下载失败时保留首字
    private async Task LoadIconAsync(FiveStarRow row)
    {
        try
        {
            if (await iconSource.FindAsync(row.Name, row.ItemType) is not { } icon
                || await images.GetAsync(icon.Url) is not { } path)
            {
                return;
            }

            var image = new BitmapImage { DecodePixelWidth = IconDecodeWidth, UriSource = new Uri(path) };
            _icons[IconKey(row)] = (image, icon.Shape);
            row.SetIcon(image, icon.Shape);
        }
        catch (Exception)
        {
            // 图片文件损坏时保留首字
        }
    }

    private static string IconKey(FiveStarRow row) => row.ItemType + "|" + row.Name;

    private sealed record LoadResult(
        IReadOnlyList<string> PlayerIds,
        string? Player,
        IReadOnlyList<GachaPoolStats> Stats,
        IReadOnlyList<GachaRecordRow> Rows);
}