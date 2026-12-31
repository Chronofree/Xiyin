using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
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
    IGachaLinkChecker linkChecker,
    IGameWatcher watcher,
    IGachaTransfer transfer,
    IGachaSheetImporter sheetImporter,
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
    private IReadOnlyList<GachaPoolStats> _stats = [];
    private int? _selectedPoolType;
    private IReadOnlyList<GachaRecordRow> _allRows = [];
    private IReadOnlyList<int?> _poolFilterTypes = [];
    private GachaRecordFilter _filter = GachaRecordFilter.Default;

    public event EventHandler<Notice>? NoticeRaised;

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

    // 当前账号有手动或模拟的记录
    [ObservableProperty]
    public partial bool HasCompleted { get; set; }

    [ObservableProperty]
    public partial string SinglePlayerText { get; set; } = "";

    // ===== 卡池与详情 =====

    // 新手卡池以外的卡池
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFoldBeginner), nameof(ShowBeginnerPools))]
    public partial IReadOnlyList<PoolCardItem> Pools { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFoldBeginner), nameof(ShowBeginnerPools), nameof(BeginnerCountText))]
    public partial IReadOnlyList<PoolCardItem> BeginnerPools { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBeginnerPools), nameof(BeginnerGlyph), nameof(BeginnerToggleName))]
    public partial bool IsBeginnerExpanded { get; set; }

    // 只有新手卡池时不显示折叠标题，直接列出来
    public bool CanFoldBeginner => Pools.Count > 0 && BeginnerPools.Count > 0;

    public bool ShowBeginnerPools => BeginnerPools.Count > 0 && (IsBeginnerExpanded || !CanFoldBeginner);

    public string BeginnerCountText => GachaText.Count(BeginnerPools.Count);

    public string BeginnerGlyph => IsBeginnerExpanded ? "\uE70D" : "\uE76C";

    public string BeginnerToggleName => IsBeginnerExpanded ? "收起新手卡池" : "展开新手卡池";

    // 全部卡池合计，包括收起的新手卡池
    [ObservableProperty]
    public partial string AllPullsText { get; set; } = GachaText.None;

    [ObservableProperty]
    public partial string AllFiveStarsText { get; set; } = GachaText.None;

    // 当前卡池是否不计第一个五星，每个 UID 的每个卡池分别设置
    [ObservableProperty]
    public partial bool SkipFirstFiveStar { get; set; }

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

    // 五星平均、UP 平均的悬停说明，没有时为 null
    [ObservableProperty]
    public partial string? AverageTooltip { get; set; }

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

    // ===== 总览 / 记录表 / 五星 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverview), nameof(IsRecordTable), nameof(IsFiveStars))]
    public partial GachaView View { get; set; }

    public bool IsOverview => View == GachaView.Overview;

    public bool IsRecordTable => View == GachaView.Table;

    public bool IsFiveStars => View == GachaView.FiveStars;

    // 五星页：角色、武器两组，没有的不列
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoCollected))]
    public partial IReadOnlyList<CollectedSection> CollectedSections { get; set; } = [];

    public bool HasNoCollected => CollectedSections.Count == 0;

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
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(UpdateButtonText), nameof(CanExportOrDelete), nameof(CanCopyLink))]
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

    // ===== 复制链接 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCopyLink))]
    public partial bool IsCheckingLink { get; set; }

    public bool CanCopyLink => IsIdle && !IsCheckingLink;

    // 只影响说明，不影响账号不一致时的确认
    public bool SkipCopyLinkWarning
    {
        get => settings.GetSkipCopyLinkWarning();
        set => settings.SetSkipCopyLinkWarning(value);
    }

    // 找到链接并确认有效；不能复制时显示原因，返回 null
    public async Task<GachaLink?> FindLinkToCopyAsync()
    {
        if (!CanCopyLink)
        {
            return null;
        }

        IsCheckingLink = true;
        HideBanner();
        NoticeRaised?.Invoke(this, new Notice(NoticeKind.Info, "正在检查链接", ""));
        try
        {
            var check = await Task.Run(() => linkChecker.FindAsync());
            if (GachaMessages.For(check) is { } notice)
            {
                ShowNotice(
                    notice,
                    withAction: check.Problem == GachaUpdateKind.LoggingDisabled,
                    transient: check.Failure is not null);
            }

            return check.Link;
        }
        catch (Exception e)
        {
            ShowBanner(new Notice(NoticeKind.Error, "复制失败", e.Message), withAction: false);
            return null;
        }
        finally
        {
            IsCheckingLink = false;
        }
    }

    // 链接是当前账号的，或还没有账号时返回 null
    public string? DescribeMismatch(GachaLink link) =>
        CurrentPlayerId is { } current && current != link.PlayerId
            ? GachaMessages.CopyLinkMismatch(link.PlayerId, current)
            : null;

    // 不进剪贴板历史，也不同步到其他设备
    public void CopyLink(GachaLink link)
    {
        try
        {
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetText(link.Url);
            var options = new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false };
            if (!Clipboard.SetContentWithOptions(package, options))
            {
                ShowNotice(new Notice(NoticeKind.Error, "复制失败", "剪贴板正被其他程序占用，请稍后再试。"), withAction: false, transient: true);
                return;
            }

            // 关闭窗口后仍能粘贴
            Clipboard.Flush();
            ShowNotice(GachaMessages.LinkCopied(), withAction: false);
        }
        catch (Exception e)
        {
            ShowNotice(new Notice(NoticeKind.Error, "复制失败", e.Message), withAction: false, transient: true);
        }
    }

    // ===== 导入、导出、删除 =====

    public bool CanExportOrDelete => IsIdle && SelectedPlayerIndex >= 0;

    public string CurrentPlayerLabel =>
        SelectedPlayerIndex >= 0 && SelectedPlayerIndex < PlayerLabels.Count ? PlayerLabels[SelectedPlayerIndex] : "";

    public int CurrentRecordCount => _allRows.Count;

    public int CompletedRecordCount => _allRows.Count(r => r.Record.Source != GachaRecordSource.Official);

    private string? CurrentPlayerId =>
        SelectedPlayerIndex >= 0 && SelectedPlayerIndex < _playerIds.Count ? _playerIds[SelectedPlayerIndex] : null;

    public Task<string?> PickImportFileAsync() => filePicker.PickImportFileAsync();

    // 不能导入时在页面上说明原因
    public async Task<GachaFileKind> CheckFileAsync(string path)
    {
        var check = await Task.Run(() => transfer.Check(path));
        if (GachaMessages.For(check) is { } notice)
        {
            ShowNotice(notice, withAction: false);
        }

        return check.Kind;
    }

    // 导入成功后切到文件里的账号
    public async Task ImportDataAsync(string path)
    {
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

    // ===== 补全记录 =====

    public async Task SaveTemplateAsync()
    {
        if (CurrentPlayerId is not { } playerId
            || await filePicker.PickTemplateFileAsync(transfer.SuggestedTemplateName(playerId)) is not { } path)
        {
            return;
        }

        var outcome = await Task.Run(() => transfer.ExportTemplate(playerId, path));
        ShowNotice(GachaMessages.TemplateSaved(outcome), withAction: false);
    }

    public Task<string?> PickTableFileAsync() => filePicker.PickTableFileAsync();

    // 算出要写入的记录；不用导入或读不了时返回 null，原因显示在页面上
    public async Task<GachaCompletionPlan?> PrepareCompletionAsync(string path)
    {
        if (CurrentPlayerId is not { } playerId)
        {
            ShowNotice(GachaMessages.NeedOfficialRecords(), withAction: false);
            return null;
        }

        var plan = await Task.Run(() => sheetImporter.Prepare(playerId, path));
        if (GachaMessages.For(plan) is { } notice)
        {
            ShowNotice(notice, withAction: false);
            return null;
        }

        return plan;
    }

    public string DescribeChange(GachaCompletionChange change) => GachaMessages.Describe(change, Catalog);

    public async Task ApplyCompletionAsync(GachaCompletionPlan plan)
    {
        var outcome = await Task.Run(() => sheetImporter.Apply(plan));
        ShowNotice(
            outcome.Kind == GachaImportKind.Imported ? GachaMessages.Completed(plan) : GachaMessages.For(outcome),
            withAction: false);
        await ReloadAsync();
    }

    public async Task DeleteCompletedAsync()
    {
        if (CurrentPlayerId is not { } playerId)
        {
            return;
        }

        try
        {
            var count = await Task.Run(() => transfer.DeleteCompleted(playerId));
            ShowNotice(GachaMessages.CompletedDeleted(count), withAction: false);
        }
        catch (Exception e)
        {
            ShowBanner(new Notice(NoticeKind.Error, "删除失败", e.Message), withAction: false);
        }

        await ReloadAsync();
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

        IsBeginnerExpanded = settings.GetBeginnerExpanded();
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

    [RelayCommand]
    private void ToggleBeginner()
    {
        IsBeginnerExpanded = !IsBeginnerExpanded;
        settings.SetBeginnerExpanded(IsBeginnerExpanded);

        // 选中的卡池被收起时换成第一个
        if (EnsureSelection())
        {
            ApplySelection();
        }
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

    // ===== 五星 =====

    public void SetView(GachaView view)
    {
        View = view;
        LoadCollectedIcons();
    }

    private void ApplyCollected()
    {
        var all = GachaCollection.Summarize(_stats);
        CollectedSections = new[]
            {
                (Title: "角色", Items: all.Where(i => !i.IsWeapon).ToList()),
                (Title: "武器", Items: all.Where(i => i.IsWeapon).ToList()),
            }
            .Where(s => s.Items.Count > 0)
            .Select(s => new CollectedSection(s.Title, s.Items))
            .ToList();
        LoadCollectedIcons();
    }

    // 打开五星页时才加载图标
    private void LoadCollectedIcons()
    {
        if (IsFiveStars)
        {
            LoadIcons(CollectedSections.SelectMany(s => s.Items));
        }
    }

    // ===== 记录表 =====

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

        _stats = GachaPoolOrder.Arrange(result.Stats);
        _allRows = result.Rows;
        HasCompleted = CompletedRecordCount > 0;
        ApplyStats();
        ContentStateName = _stats.Count == 0 ? "Empty" : "Ready";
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
        EnsureSelection();
        Pools = BuildCards(beginner: false);
        BeginnerPools = BuildCards(beginner: true);

        var totals = GachaTotals.Of(_stats);
        AllPullsText = GachaText.Count(totals.Pulls);
        AllFiveStarsText = GachaText.Count(totals.FiveStars);

        ApplySelection();
        ApplyPoolFilterOptions();
        ApplyRecords();
        ApplyCollected();
    }

    private List<PoolCardItem> BuildCards(bool beginner) =>
        _stats.Where(s => s.Pool.Beginner == beginner).Select(s => new PoolCardItem(s, SelectPool)).ToList();

    // 选中的卡池不在了或被收起时选第一个；换了返回 true
    private bool EnsureSelection()
    {
        var selectable = GachaPoolOrder.Selectable(_stats, IsBeginnerExpanded);
        if (selectable.Any(s => s.Pool.Type == _selectedPoolType))
        {
            return false;
        }

        _selectedPoolType = selectable.FirstOrDefault()?.Pool.Type;
        return true;
    }

    private void ApplyPoolFilterOptions()
    {
        _poolFilterTypes = _stats.Select(s => (int?)s.Pool.Type).Prepend(null).ToList();
        if (!_poolFilterTypes.Contains(_filter.PoolType))
        {
            _filter = _filter with { PoolType = null };
        }

        PoolFilterLabels = _stats.Select(s => s.Pool.DisplayName).Prepend("全部卡池").ToList();
        PoolFilterIndex = -1;
        PoolFilterIndex = _poolFilterTypes.ToList().IndexOf(_filter.PoolType);
    }

    private void ApplyRecords()
    {
        var items = _allRows
            .Where(r => _filter.Matches(r.Record))
            .Select(r => new RecordRowItem(r, Catalog.Find(r.Record.PoolType).DisplayName))
            .ToList();

        RecordRows = items;
        RecordCountText = GachaText.RecordCount(items.Count);
        HasNoRecordRows = items.Count == 0;
    }

    private void ApplySelection()
    {
        foreach (var item in Pools.Concat(BeginnerPools))
        {
            item.IsSelected = item.Type == _selectedPoolType;
        }

        var stats = _stats.FirstOrDefault(s => s.Pool.Type == _selectedPoolType);
        HasDetail = stats is not null;
        if (stats is null)
        {
            FiveStarRows = [];
            return;
        }

        SkipFirstFiveStar = stats.SkipsFirstFiveStar;
        DetailTitle = stats.Pool.DisplayName;
        DetailRange = GachaText.DateRange(stats.FirstTime, stats.LastTime);
        TotalText = GachaText.Count(stats.Total);
        FiveStarCountText = GachaText.Count(stats.FiveStarCount);
        FourStarText = GachaText.Count(stats.FourStarCount);
        AverageText = GachaText.Average(stats.AveragePullsPerFiveStar);
        ShowFiftyFifty = stats.Pool.FiftyFifty;
        UpAverageText = GachaText.Average(stats.AveragePullsPerUp);
        WinRateText = GachaText.WinRate(stats.FiftyFiftyWon, stats.FiftyFiftyLost);
        WinRateTooltip = GachaText.WinRateDetail(stats.FiftyFiftyWon, stats.FiftyFiftyLost)
            + (stats.SkipsFirstFiveStar ? " · " + GachaText.FirstSkipped : "");
        AverageTooltip = stats.SkipsFirstFiveStar ? GachaText.FirstSkipped : null;
        FiveStarRows = FiveStarRow.Build(stats, DateTimeOffset.Now, FiveStarRows);
        LoadIcons(FiveStarRows.Where(r => r.IsFiveStar));
        DetailShown?.Invoke(this, EventArgs.Empty);
    }

    private void LoadIcons(IEnumerable<GachaIconItem> items)
    {
        foreach (var item in items.Where(i => i.Icon is null))
        {
            if (_icons.TryGetValue(IconKey(item), out var icon))
            {
                item.SetIcon(icon.Image, icon.Shape);
            }
            else
            {
                _ = LoadIconAsync(item);
            }
        }
    }

    // 找不到或下载失败时保留首字
    private async Task LoadIconAsync(GachaIconItem item)
    {
        try
        {
            if (await iconSource.FindAsync(item.Name, item.ItemType) is not { } icon
                || await images.GetAsync(icon.Url) is not { } path)
            {
                return;
            }

            var image = new BitmapImage { DecodePixelWidth = IconDecodeWidth, UriSource = new Uri(path) };
            _icons[IconKey(item)] = (image, icon.Shape);
            item.SetIcon(image, icon.Shape);
        }
        catch (Exception)
        {
            // 图片文件损坏时保留首字
        }
    }

    private static string IconKey(GachaIconItem item) => item.ItemType + "|" + item.Name;

    private sealed record LoadResult(
        IReadOnlyList<string> PlayerIds,
        string? Player,
        IReadOnlyList<GachaPoolStats> Stats,
        IReadOnlyList<GachaRecordRow> Rows);
}