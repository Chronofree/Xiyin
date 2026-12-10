using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Xiyin.Core.Common;
using Xiyin.Core.Community;
using Xiyin.Core.Game;

namespace Xiyin.Features.AccountInfo;

public sealed partial class AccountInfoViewModel(
    ICommunityAccountStore accountStore,
    ICommunityDataService dataService,
    ICommunityViewSettings viewSettings,
    IGameDataRefresher refresher,
    CommunitySignOut signOut,
    ISignSettings signSettings,
    SignViewModel sign,
    TowerViewModel tower,
    BriefingViewModel briefing,
    TimeProvider time) : ObservableObject
{
    private static readonly TimeSpan ClockInterval = TimeSpan.FromMinutes(1);

    private DispatcherQueue? _dispatcher;
    private LoadingGate? _loadingGate;
    private IReadOnlyList<CommunityAccount> _accounts = Array.Empty<CommunityAccount>();
    private GameDataSnapshot? _snapshot;
    private string? _overviewError;
    private int _clockVersion;
    private bool _requested;
    private bool _signBannerDismissed;

    public event EventHandler<Notice>? NoticeRaised;

    private LoadingGate Loading => _loadingGate ??= new LoadingGate(time);

    public SignViewModel Sign { get; } = sign;

    public TowerViewModel Tower { get; } = tower;

    public BriefingViewModel Briefing { get; } = briefing;

    private CommunityAccount? CurrentAccount =>
        SelectedAccountIndex >= 0 && SelectedAccountIndex < _accounts.Count ? _accounts[SelectedAccountIndex] : null;

    // ===== 页面状态：Loading / Empty / Error / Ready =====

    [ObservableProperty]
    public partial string ContentStateName { get; set; } = "";

    [ObservableProperty]
    public partial string ErrorText { get; set; } = "";

    // ===== 视图：0 概览、1 签到、2 深塔、3 简报 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverview), nameof(IsSign), nameof(IsTower), nameof(IsBriefing))]
    public partial int ViewIndex { get; set; }

    public bool IsOverview => ViewIndex == 0;

    public bool IsSign => ViewIndex == 1;

    public bool IsTower => ViewIndex == 2;

    public bool IsBriefing => ViewIndex == 3;

    partial void OnViewIndexChanged(int value)
    {
        ShowSign(force: false);
        ShowTower();
        ShowBriefing();
    }

    // 签到视图显示时才读签到状态
    private void ShowSign(bool force)
    {
        if (IsSign && CurrentAccount is { } account && _dispatcher is not null)
        {
            _ = Sign.ShowAsync(account, force);
        }
    }

    public void RetrySign() => ShowSign(force: true);

    // 深塔视图显示时才读深塔
    private void ShowTower()
    {
        if (IsTower && CurrentAccount is { } account && _dispatcher is not null)
        {
            _ = Tower.ShowAsync(account, force: false);
        }
    }

    // 简报视图显示时才读简报
    private void ShowBriefing()
    {
        if (IsBriefing && CurrentAccount is { } account && _dispatcher is not null)
        {
            _ = Briefing.ShowAsync(account, force: false);
        }
    }

    // ===== 提示条：今天的自动签到失败 =====

    [ObservableProperty]
    public partial bool SignBannerVisible { get; set; }

    [ObservableProperty]
    public partial string SignBannerText { get; set; } = "";

    [RelayCommand]
    private void DismissSignBanner()
    {
        _signBannerDismissed = true;
        SignBannerVisible = false;
    }

    // ===== 账号 =====

    [ObservableProperty]
    public partial IReadOnlyList<string> AccountLabels { get; set; } = Array.Empty<string>();

    [ObservableProperty]
    public partial int SelectedAccountIndex { get; set; } = -1;

    [ObservableProperty]
    public partial bool HasMultipleAccounts { get; set; }

    [ObservableProperty]
    public partial bool HasSingleAccount { get; set; }

    [ObservableProperty]
    public partial string SingleAccountText { get; set; } = "";

    // ===== 刷新 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(RefreshButtonText))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRefreshing { get; set; }

    public bool IsIdle => !IsRefreshing;

    public string RefreshButtonText => IsRefreshing ? "正在刷新" : "刷新";

    // ===== 概览 =====

    [ObservableProperty]
    public partial IReadOnlyList<OverviewTile> MainTiles { get; set; } = Array.Empty<OverviewTile>();

    [ObservableProperty]
    public partial IReadOnlyList<OverviewTile> WeeklyTiles { get; set; } = Array.Empty<OverviewTile>();

    [ObservableProperty]
    public partial IReadOnlyList<OverviewTile> TowerTiles { get; set; } = Array.Empty<OverviewTile>();

    [ObservableProperty]
    public partial IReadOnlyList<OverviewTile> BoxTiles { get; set; } = Array.Empty<OverviewTile>();

    [ObservableProperty]
    public partial bool HasDaily { get; set; }

    [ObservableProperty]
    public partial bool HasBoxes { get; set; }

    [ObservableProperty]
    public partial bool ShowBoxesMissing { get; set; }

    [ObservableProperty]
    public partial string UpdatedText { get; set; } = "";

    [ObservableProperty]
    public partial bool ShowOverviewLoading { get; set; }

    [ObservableProperty]
    public partial bool ShowOverviewError { get; set; }

    [ObservableProperty]
    public partial bool ShowOverviewNoData { get; set; }

    [ObservableProperty]
    public partial string OverviewErrorText { get; set; } = "";

    // ===== 提示条：登录失效 =====

    [ObservableProperty]
    public partial bool BannerVisible { get; set; }

    [ObservableProperty]
    public partial string BannerText { get; set; } = "";

    // ===== 页面进入与离开 =====

    public void Activate()
    {
        if (_dispatcher is not null)
        {
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        refresher.Changed += OnRefreshChanged;
        Sign.NoticeRaised += OnSignNotice;
        Sign.LoginExpired += OnSignLoginExpired;
        Tower.NoticeRaised += OnSignNotice;
        Tower.LoginExpired += OnSignLoginExpired;
        Briefing.NoticeRaised += OnSignNotice;
        Briefing.LoginExpired += OnSignLoginExpired;
        _ = RunClockAsync(++_clockVersion);
        _ = ReloadAsync(autoRefresh: true);
    }

    public void Deactivate()
    {
        refresher.Changed -= OnRefreshChanged;
        Sign.NoticeRaised -= OnSignNotice;
        Sign.LoginExpired -= OnSignLoginExpired;
        Tower.NoticeRaised -= OnSignNotice;
        Tower.LoginExpired -= OnSignLoginExpired;
        Briefing.NoticeRaised -= OnSignNotice;
        Briefing.LoginExpired -= OnSignLoginExpired;
        _clockVersion++;
        _dispatcher = null;
    }

    private void OnSignNotice(object? sender, Notice notice) => NoticeRaised?.Invoke(this, notice);

    private void OnSignLoginExpired(object? sender, EventArgs e) => _ = ReloadAsync(autoRefresh: false);

    // 登录窗口保存了账号：切到这个账号的第一个角色
    public void OnAccountSaved(LoginOutcome outcome)
    {
        if (outcome.Roles.Count == 0)
        {
            return;
        }

        viewSettings.SetSelectedAccount(CommunityViewSettings.KeyOf(outcome.Roles[0]));
        if (_dispatcher is not null)
        {
            var title = outcome.Kind == LoginOutcomeKind.Updated ? "已重新登录" : "登录成功";
            NoticeRaised?.Invoke(this, new Notice(NoticeKind.Success, title, outcome.Message));
            _ = ReloadAsync(autoRefresh: true);
        }
    }

    public void SetView(int index) => ViewIndex = index;

    public void SelectAccount(int index)
    {
        if (index < 0 || index >= _accounts.Count || index == SelectedAccountIndex)
        {
            return;
        }

        viewSettings.SetSelectedAccount(CommunityViewSettings.KeyOf(_accounts[index]));
        _ = ReloadAsync(autoRefresh: true);
    }

    // ===== 账号管理 =====

    [ObservableProperty]
    public partial bool HasAccount { get; set; }

    [ObservableProperty]
    public partial bool AutoSignChecked { get; set; }

    public string CurrentAccountLabel => CurrentAccount is { } account ? CommunityOverview.AccountLabel(account) : "";

    // 退出时同一社区账号下的角色一起退出
    public int CurrentUserRoleCount => CurrentAccount is { } account ? _accounts.Count(a => a.UserId == account.UserId) : 0;

    public IReadOnlyList<string> ManageLabels =>
        _accounts.Select(a => a.LoginExpired ? CommunityOverview.AccountLabel(a) + " · 登录已失效" : CommunityOverview.AccountLabel(a)).ToList();

    public int MainIndex => _accounts.ToList().FindIndex(a => a.IsMain);

    public async Task SetAutoSignAsync(bool enabled)
    {
        if (CurrentAccount is not { } account)
        {
            return;
        }

        try
        {
            await Task.Run(() => accountStore.SetAutoSign(account.Id, enabled));
        }
        catch (Exception e)
        {
            NoticeRaised?.Invoke(this, new Notice(NoticeKind.Error, "保存失败", e.Message));
        }

        await ReloadAsync(autoRefresh: false);
    }

    public async Task SetMainAsync(int index)
    {
        if (index < 0 || index >= _accounts.Count || _accounts[index].IsMain)
        {
            return;
        }

        var account = _accounts[index];
        try
        {
            await Task.Run(() => accountStore.SetMain(account.Id));
            NoticeRaised?.Invoke(this, new Notice(NoticeKind.Success, "已设为主账号", $"主页信息卡会显示 {account.RoleName} 的体力。"));
        }
        catch (Exception e)
        {
            NoticeRaised?.Invoke(this, new Notice(NoticeKind.Error, "保存失败", e.Message));
        }

        await ReloadAsync(autoRefresh: false);
    }

    public async Task SignOutAsync(bool deleteRecords)
    {
        if (CurrentAccount is not { } account)
        {
            return;
        }

        try
        {
            var result = await Task.Run(() => signOut.Run(account.UserId, deleteRecords));
            var records = deleteRecords
                ? $"删除了 {result.SignRecords} 条签到记录、{result.TowerRecords} 期深塔记录、{result.BriefingRecords} 期简报记录。"
                : "签到、深塔和简报记录仍保留在本机。";
            NoticeRaised?.Invoke(this, new Notice(NoticeKind.Success, "已退出账号", $"{account.RoleName} 已退出，{records}"));
        }
        catch (Exception e)
        {
            NoticeRaised?.Invoke(this, new Notice(NoticeKind.Error, "退出失败", e.Message));
        }

        await ReloadAsync(autoRefresh: false);
    }

    // ===== 读取本地数据 =====

    public async Task ReloadAsync(bool autoRefresh)
    {
        var version = Loading.Begin();
        var saved = viewSettings.GetSelectedAccount();
        var now = time.GetUtcNow();
        var load = Task.Run(() => Load(saved, now));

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

        _accounts = result.Accounts;
        AccountLabels = result.Accounts.Select(CommunityOverview.AccountLabel).ToList();
        SelectedAccountIndex = -1;
        SelectedAccountIndex = result.Index;
        HasMultipleAccounts = _accounts.Count > 1;
        HasSingleAccount = _accounts.Count == 1;
        SingleAccountText = HasSingleAccount ? AccountLabels[0] : "";
        HasAccount = CurrentAccount is not null;
        AutoSignChecked = CurrentAccount?.AutoSign ?? false;

        _snapshot = result.Snapshot;
        _overviewError = null;
        IsRefreshing = CurrentAccount is { } current && refresher.IsRefreshing(current);
        ApplySnapshot();
        ApplyBanner();
        SignBannerText = result.SignBanner ?? "";
        SignBannerVisible = result.SignBanner is not null && !_signBannerDismissed;

        if (CurrentAccount is not { } account)
        {
            Sign.Clear();
            Tower.Clear();
            Briefing.Clear();
            ContentStateName = "Empty";
            return;
        }

        ContentStateName = "Ready";
        ShowSign(force: false);
        ShowTower();
        ShowBriefing();
        if (autoRefresh && result.NeedsRefresh && !account.LoginExpired)
        {
            RequestRefresh(account);
        }
    }

    private LoadResult Load(string? saved, DateTimeOffset now)
    {
        var accounts = accountStore.GetAll();
        var index = CommunityViewSettings.ChooseAccount(accounts, saved);
        var banner = SignMessages.BannerText(signSettings.GetReport(), now);
        if (index < 0)
        {
            return new LoadResult(accounts, index, null, false, banner);
        }

        var account = accounts[index];
        return new LoadResult(accounts, index, dataService.GetCached(account), dataService.NeedsRefresh(account, now), banner);
    }

    // ===== 刷新 =====

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Refresh()
    {
        if (CurrentAccount is { } account)
        {
            RequestRefresh(account);
        }
    }

    // 主页和游戏退出时也会刷新，结果都从 OnRefreshChanged 进来
    private void RequestRefresh(CommunityAccount account)
    {
        _requested = true;
        _overviewError = null;
        IsRefreshing = true;
        UpdateOverviewState();
        _ = refresher.RefreshAsync(account);
    }

    private void OnRefreshChanged(object? sender, GameDataRefreshEvent e) => _dispatcher?.TryEnqueue(() => ApplyRefresh(e));

    private void ApplyRefresh(GameDataRefreshEvent e)
    {
        if (CurrentAccount is not { } account || CommunityViewSettings.KeyOf(account) != e.AccountKey)
        {
            return;
        }

        IsRefreshing = refresher.IsRefreshing(account);
        if (e.Result is not { } result)
        {
            _overviewError = null;
            UpdateOverviewState();
            return;
        }

        var requested = _requested;
        _requested = false;

        if (result.IsSuccess && result.Value is { } snapshot)
        {
            _snapshot = snapshot;
            ApplySnapshot();
            return;
        }

        if (result.Status == CommunityApiStatus.LoginExpired)
        {
            UpdateOverviewState();
            _ = ReloadAsync(autoRefresh: false);
            return;
        }

        var reason = result is { Status: CommunityApiStatus.InvalidResponse, Message: { Length: > 0 } message }
            ? message
            : CommunityText.Describe(result);
        if (HasDaily)
        {
            UpdateOverviewState();
            if (requested)
            {
                NoticeRaised?.Invoke(this, new Notice(NoticeKind.Error, "刷新失败", reason + "，显示的是上次的结果。"));
            }
        }
        else
        {
            _overviewError = reason;
            UpdateOverviewState();
        }
    }

    // ===== 显示 =====

    private void ApplySnapshot()
    {
        var now = time.GetUtcNow();
        if (_snapshot is { Daily: { } daily, DailyAt: { } dailyAt })
        {
            var sections = CommunityOverview.Build(daily, now);
            MainTiles = Same(MainTiles, sections.Main);
            WeeklyTiles = Same(WeeklyTiles, sections.Weekly);
            TowerTiles = Same(TowerTiles, sections.Towers);
            UpdatedText = CommunityOverview.UpdatedText(dailyAt, now, time.LocalTimeZone);
            HasDaily = true;
        }
        else
        {
            MainTiles = Array.Empty<OverviewTile>();
            WeeklyTiles = Array.Empty<OverviewTile>();
            TowerTiles = Array.Empty<OverviewTile>();
            UpdatedText = "";
            HasDaily = false;
        }

        var boxes = _snapshot?.Base is { } basic ? CommunityOverview.Boxes(basic) : Array.Empty<OverviewTile>();
        BoxTiles = Same(BoxTiles, boxes);
        HasBoxes = boxes.Count > 0;
        ShowBoxesMissing = HasDaily && !HasBoxes;

        UpdateOverviewState();
    }

    private void UpdateOverviewState()
    {
        ShowOverviewLoading = !HasDaily && IsRefreshing;
        ShowOverviewError = !HasDaily && !IsRefreshing && _overviewError is not null;
        ShowOverviewNoData = !HasDaily && !IsRefreshing && _overviewError is null;
        OverviewErrorText = _overviewError ?? "";
    }

    private void ApplyBanner()
    {
        var account = CurrentAccount;
        BannerVisible = account is { LoginExpired: true };
        BannerText = account is null ? "" : $"{account.RoleName} 的登录信息已失效，自动签到已停止。重新登录后，原来的签到、深塔和简报记录都会保留。";
    }

    // 内容没变时保留原列表，避免每分钟重建界面元素
    private static IReadOnlyList<OverviewTile> Same(IReadOnlyList<OverviewTile> current, IReadOnlyList<OverviewTile> next) =>
        current.SequenceEqual(next) ? current : next;

    // 体力推算和剩余时间每分钟更新一次
    private async Task RunClockAsync(int version)
    {
        while (true)
        {
            await Task.Delay(ClockInterval, time);
            if (version != _clockVersion || _dispatcher is null)
            {
                return;
            }

            ApplySnapshot();
        }
    }

    private sealed record LoadResult(
        IReadOnlyList<CommunityAccount> Accounts,
        int Index,
        GameDataSnapshot? Snapshot,
        bool NeedsRefresh,
        string? SignBanner);
}
