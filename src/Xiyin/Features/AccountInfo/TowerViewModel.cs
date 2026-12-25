using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Xiyin.Core.Community;
using Xiyin.Core.Game;

namespace Xiyin.Features.AccountInfo;

// 账号信息页的“深塔”视图
public sealed partial class TowerViewModel(
    ITowerService towers,
    CommunityImageCache images,
    TimeProvider time) : ObservableObject
{
    private const int IconDecodeWidth = 64;
    private const string ExpiredText = "登录已失效，重新登录后才能读取深塔。";

    private CommunityAccount? _account;
    private IReadOnlyList<TowerPeriod> _periods = Array.Empty<TowerPeriod>();
    private TowerRecord? _record;
    private string? _error;
    private int _version;

    public event EventHandler<Notice>? NoticeRaised;

    public event EventHandler? LoginExpired;

    private TowerKind Kind => TowerKinds.All[Math.Clamp(KindIndex, 0, TowerKinds.All.Count - 1)];

    // ===== 种类和期数 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdversity), nameof(IsMatrix), nameof(IsSlash))]
    public partial int KindIndex { get; set; }

    // 切换种类：新内容已经显示时返回 true，页面这时再播放动画
    public async Task<bool> SetKindAsync(int index)
    {
        if (index == KindIndex)
        {
            return false;
        }

        KindIndex = index;
        if (_account is null)
        {
            return false;
        }

        var version = ++_version;
        await LoadPeriodsAsync(version, keepEndAt: null);
        return version == _version;
    }

    [ObservableProperty]
    public partial IReadOnlyList<string> PeriodLabels { get; set; } = Array.Empty<string>();

    [ObservableProperty]
    public partial int SelectedPeriodIndex { get; set; } = -1;

    [ObservableProperty]
    public partial bool HasPeriods { get; set; }

    [ObservableProperty]
    public partial string Caption { get; set; } = "";

    // ===== 状态 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRefresh), nameof(RefreshButtonText))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRefreshing { get; set; }

    public bool CanRefresh => !IsRefreshing;

    public string RefreshButtonText => IsRefreshing ? "正在刷新" : "刷新";

    [ObservableProperty]
    public partial bool ShowLoading { get; set; }

    [ObservableProperty]
    public partial bool ShowError { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = "";

    [ObservableProperty]
    public partial bool ShowNoPeriods { get; set; }

    [ObservableProperty]
    public partial bool ShowNoRecord { get; set; }

    [ObservableProperty]
    public partial bool ShowContent { get; set; }

    public bool IsAdversity => KindIndex == 0;

    public bool IsMatrix => KindIndex == 1;

    public bool IsSlash => KindIndex == 2;

    // ===== 内容 =====

    [ObservableProperty]
    public partial IReadOnlyList<OverviewTile> SummaryTiles { get; set; } = Array.Empty<OverviewTile>();

    [ObservableProperty]
    public partial IReadOnlyList<TowerDifficultyItem> Difficulties { get; set; } = Array.Empty<TowerDifficultyItem>();

    [ObservableProperty]
    public partial IReadOnlyList<MatrixModeItem> Modes { get; set; } = Array.Empty<MatrixModeItem>();

    [ObservableProperty]
    public partial IReadOnlyList<SlashDifficultyItem> SlashDifficulties { get; set; } = Array.Empty<SlashDifficultyItem>();

    // ===== 显示 =====

    // force：不管上次什么时候读过，都重新读
    public async Task ShowAsync(CommunityAccount account, bool force)
    {
        var changed = _account is null || CommunityViewSettings.KeyOf(_account) != CommunityViewSettings.KeyOf(account);
        _account = account;
        if (changed)
        {
            _error = null;
            await LoadPeriodsAsync(++_version, keepEndAt: null);
        }

        if (account.LoginExpired)
        {
            if (!HasPeriods)
            {
                _error = ExpiredText;
                UpdateState();
            }

            return;
        }

        bool stale;
        try
        {
            stale = force || await Task.Run(() => towers.NeedsRefresh(account, time.GetUtcNow()));
        }
        catch (Exception)
        {
            stale = true;
        }

        if (stale)
        {
            await RunRefreshAsync(account, requested: force);
        }
    }

    public void Clear()
    {
        _version++;
        _account = null;
        _periods = Array.Empty<TowerPeriod>();
        _record = null;
        _error = null;
        PeriodLabels = Array.Empty<string>();
        SelectedPeriodIndex = -1;
        HasPeriods = false;
        Caption = "";
        ClearContent();
        UpdateState();
    }

    public void SelectPeriod(int index)
    {
        if (index < 0 || index >= _periods.Count || index == SelectedPeriodIndex)
        {
            return;
        }

        SelectedPeriodIndex = index;
        _ = LoadRecordAsync(++_version, _periods[index]);
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => _account is { } account ? RunRefreshAsync(account, requested: true) : Task.CompletedTask;

    private async Task RunRefreshAsync(CommunityAccount account, bool requested)
    {
        if (IsRefreshing)
        {
            return;
        }

        IsRefreshing = true;
        _error = null;
        UpdateState();

        CommunityResult<bool> result;
        try
        {
            result = await Task.Run(() => towers.RefreshAsync(account));
        }
        catch (Exception e)
        {
            result = CommunityResult<bool>.Fail(CommunityApiStatus.InvalidResponse, message: e.Message);
        }

        IsRefreshing = false;
        if (_account is null || CommunityViewSettings.KeyOf(_account) != CommunityViewSettings.KeyOf(account))
        {
            return;
        }

        // 部分失败时已取到的也存了，先重新读本地
        var showing = SelectedPeriodIndex >= 0 && SelectedPeriodIndex < _periods.Count ? _periods[SelectedPeriodIndex].EndAt : (DateTimeOffset?)null;
        await LoadPeriodsAsync(++_version, keepEndAt: SelectedPeriodIndex > 0 ? showing : null);

        if (result.IsSuccess)
        {
            return;
        }

        if (result.Status == CommunityApiStatus.LoginExpired)
        {
            LoginExpired?.Invoke(this, EventArgs.Empty);
        }

        var reason = result.Status == CommunityApiStatus.LoginExpired
            ? ExpiredText
            : result is { Status: CommunityApiStatus.InvalidResponse, Message: { Length: > 0 } message }
                ? message
                : CommunityText.Describe(result);

        if (HasPeriods)
        {
            if (requested)
            {
                NoticeRaised?.Invoke(this, new Notice(NoticeKind.Error, "刷新失败", reason + "，显示的是本机保存的记录。"));
            }
        }
        else
        {
            _error = reason;
            UpdateState();
        }
    }

    // keepEndAt：仍显示这一期；为 null 时显示最新一期
    private async Task LoadPeriodsAsync(int version, DateTimeOffset? keepEndAt)
    {
        if (_account is not { } account)
        {
            return;
        }

        var kind = Kind;
        IReadOnlyList<TowerPeriod> periods;
        try
        {
            periods = await Task.Run(() => towers.GetPeriods(account, kind));
        }
        catch (Exception e)
        {
            if (version == _version)
            {
                _error = e.Message;
                UpdateState();
            }

            return;
        }

        if (version != _version)
        {
            return;
        }

        var now = time.GetUtcNow();
        _periods = periods;
        PeriodLabels = periods
            .Select((p, i) => TowerText.PeriodLabel(p.EndAt, TowerText.IsCurrent(periods, i, now), time.LocalTimeZone))
            .ToList();
        HasPeriods = periods.Count > 0;

        var index = keepEndAt is { } end ? Math.Max(0, periods.ToList().FindIndex(p => p.EndAt == end)) : 0;
        SelectedPeriodIndex = -1;
        if (periods.Count == 0)
        {
            _record = null;
            Caption = "";
            ClearContent();
            UpdateState();
            return;
        }

        SelectedPeriodIndex = index;
        await LoadRecordAsync(version, periods[index]);
    }

    private async Task LoadRecordAsync(int version, TowerPeriod period)
    {
        if (_account is not { } account)
        {
            return;
        }

        TowerRecord? record;
        try
        {
            record = await Task.Run(() => towers.Get(account, period.Kind, period.EndAt));
        }
        catch (Exception e)
        {
            record = null;
            _error = e.Message;
        }

        if (version != _version)
        {
            return;
        }

        _record = record;
        Caption = record is null ? "" : TowerText.Caption(record.EndAt, record.FetchedAt, time.GetUtcNow(), time.LocalTimeZone);
        ApplyRecord(record);
        UpdateState();
    }

    private void ApplyRecord(TowerRecord? record)
    {
        ClearContent();
        if (record is not { HasRecord: true })
        {
            return;
        }

        var icons = new List<IIconItem>();
        switch (record.Kind)
        {
            case TowerKind.Adversity when TowerParser.ReadAdversity(record.Json) is { } data:
                var difficulties = data.Difficulties.Select(d => new TowerDifficultyItem(d)).ToList();
                SummaryTiles = data.Difficulties
                    .Select(d => new OverviewTile(d.Name, TowerText.Stars(d.Star, d.MaxStar), ""))
                    .ToList();
                Difficulties = difficulties;
                icons.AddRange(difficulties.SelectMany(d => d.Areas).SelectMany(a => a.Floors).SelectMany(f => f.Roles));
                break;

            case TowerKind.Matrix when TowerParser.ReadMatrix(record.Json) is { } data:
                var modes = data.Modes.Where(m => m.HasRecord).Select(m => new MatrixModeItem(m)).ToList();
                var tiles = data.Modes
                    .Where(m => m.HasRecord)
                    .Select(m => new OverviewTile(m.Name, TowerText.Number(m.Score), TowerText.MatrixMode(m)))
                    .ToList();
                tiles.Add(new OverviewTile("奖励", TowerText.Reward(data), ""));
                SummaryTiles = tiles;
                Modes = modes;
                foreach (var team in modes.SelectMany(m => m.Teams))
                {
                    icons.AddRange(team.Roles);
                    icons.AddRange(team.Buffs);
                }

                break;

            case TowerKind.Slash when TowerParser.ReadSlash(record.Json) is { } data:
                var slash = data.Difficulties.Select(d => new SlashDifficultyItem(d)).ToList();
                SummaryTiles = data.Difficulties
                    .Select(d => new OverviewTile(d.Name, TowerText.SlashScore(d), ""))
                    .ToList();
                SlashDifficulties = slash;
                foreach (var half in slash.SelectMany(d => d.Challenges).SelectMany(c => c.Halves))
                {
                    icons.AddRange(half.Roles);
                    if (half.HasBuff)
                    {
                        icons.Add(half.Buff);
                    }
                }

                break;
        }

        foreach (var item in icons)
        {
            _ = LoadIconAsync(item);
        }
    }

    private void ClearContent()
    {
        SummaryTiles = Array.Empty<OverviewTile>();
        Difficulties = Array.Empty<TowerDifficultyItem>();
        Modes = Array.Empty<MatrixModeItem>();
        SlashDifficulties = Array.Empty<SlashDifficultyItem>();
    }

    private void UpdateState()
    {
        var hasContent = SummaryTiles.Count > 0;
        ShowLoading = !HasPeriods && IsRefreshing;
        ShowError = !HasPeriods && !IsRefreshing && _error is not null;
        ShowNoPeriods = !HasPeriods && !IsRefreshing && _error is null;
        ShowNoRecord = HasPeriods && _record is not null && !hasContent;
        ShowContent = HasPeriods && hasContent;
        ErrorText = _error ?? "";
    }

    // 图片下载失败时保留占位
    private async Task LoadIconAsync(IIconItem item)
    {
        if (item.IconUrl.Length == 0)
        {
            return;
        }

        var path = await images.GetAsync(item.IconUrl);
        if (path is null)
        {
            return;
        }

        try
        {
            item.Icon = new BitmapImage { DecodePixelWidth = IconDecodeWidth, UriSource = new Uri(path) };
        }
        catch (Exception)
        {
            // 图片文件损坏时保留占位
        }
    }
}
