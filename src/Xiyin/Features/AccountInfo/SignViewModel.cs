using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Xiyin.Core.Community;
using Xiyin.Core.Game;

namespace Xiyin.Features.AccountInfo;

// 账号信息页的“签到”视图
public sealed partial class SignViewModel(
    ICommunitySignService signService,
    ISignRecordStore recordStore,
    CommunityImageCache images,
    TimeProvider time) : ObservableObject
{
    private static readonly TimeSpan StatusLifetime = TimeSpan.FromMinutes(10);
    private const int IconDecodeWidth = 80;
    private const string ExpiredText = "登录已失效，重新登录后才能查看签到。";

    private CommunityAccount? _account;
    private IReadOnlyList<SignRecord> _records = Array.Empty<SignRecord>();
    private SignMonth _month;
    private DateTimeOffset? _statusAt;
    private int _version;

    public event EventHandler<Notice>? NoticeRaised;

    public event EventHandler? LoginExpired;

    // ===== 本月签到 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStatusLoading))]
    public partial bool IsLoadingStatus { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStatusLoading), nameof(CanSign), nameof(SignButtonText))]
    [NotifyCanExecuteChangedFor(nameof(SignNowCommand))]
    public partial bool HasStatus { get; set; }

    public bool ShowStatusLoading => IsLoadingStatus && !HasStatus;

    [ObservableProperty]
    public partial bool ShowStatusError { get; set; }

    [ObservableProperty]
    public partial string StatusErrorText { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<SignRewardItem> Cells { get; set; } = Array.Empty<SignRewardItem>();

    [ObservableProperty]
    public partial string SummaryText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSign), nameof(SignButtonText))]
    [NotifyCanExecuteChangedFor(nameof(SignNowCommand))]
    public partial bool SignedToday { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSign), nameof(SignButtonText))]
    [NotifyCanExecuteChangedFor(nameof(SignNowCommand))]
    public partial bool IsSigning { get; set; }

    public bool CanSign => HasStatus && !SignedToday && !IsSigning;

    public string SignButtonText => IsSigning ? "正在签到" : SignedToday ? "已签到" : "立即签到";

    // ===== 物品统计 =====

    [ObservableProperty]
    public partial string MonthLabel { get; set; } = "";

    [ObservableProperty]
    public partial bool CanPreviousMonth { get; set; }

    [ObservableProperty]
    public partial bool CanNextMonth { get; set; }

    [ObservableProperty]
    public partial bool IsNotThisMonth { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SignTotalItem> MonthItems { get; set; } = Array.Empty<SignTotalItem>();

    [ObservableProperty]
    public partial bool ShowMonthEmpty { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SignTotalItem> TotalItems { get; set; } = Array.Empty<SignTotalItem>();

    [ObservableProperty]
    public partial string TotalCaption { get; set; } = "";

    // ===== 显示 =====

    // force：不管上次什么时候读过，都重新读签到状态
    public async Task ShowAsync(CommunityAccount account, bool force)
    {
        var version = ++_version;
        var now = time.GetUtcNow();
        if (_account is null || CommunityViewSettings.KeyOf(_account) != CommunityViewSettings.KeyOf(account))
        {
            Reset();
            _month = SignMonth.Of(now);
        }

        _account = account;
        await LoadRecordsAsync(version);

        var fresh = _statusAt is { } at && now - at < StatusLifetime && SignSchedule.ServerDay(at) == SignSchedule.ServerDay(now);
        if (version != _version)
        {
            return;
        }

        if (!force && fresh)
        {
            // 状态不重新读，但给上次没下载到图标的格子再试一次
            LoadIcons(Cells.Where(c => c.Icon is null));
            return;
        }

        if (account.LoginExpired)
        {
            ShowFailure(ExpiredText);
            return;
        }

        IsLoadingStatus = true;
        ShowStatusError = false;

        CommunityResult<SignStatus> result;
        try
        {
            result = await Task.Run(() => signService.GetStatusAsync(account));
        }
        catch (Exception e)
        {
            result = CommunityResult<SignStatus>.Fail(CommunityApiStatus.InvalidResponse, message: e.Message);
        }

        if (version != _version)
        {
            return;
        }

        IsLoadingStatus = false;
        if (result.IsSuccess && result.Value is { } status)
        {
            _statusAt = now;
            ApplyStatus(status);
            await LoadRecordsAsync(version);
            return;
        }

        if (result.Status == CommunityApiStatus.LoginExpired)
        {
            LoginExpired?.Invoke(this, EventArgs.Empty);
            ShowFailure(ExpiredText);
            return;
        }

        ShowFailure(result is { Status: CommunityApiStatus.InvalidResponse, Message: { Length: > 0 } message }
            ? message
            : CommunityText.Describe(result));
    }

    public void Clear()
    {
        _version++;
        _account = null;
        Reset();
    }

    [RelayCommand(CanExecute = nameof(CanSign))]
    private async Task SignNowAsync()
    {
        if (_account is not { } account)
        {
            return;
        }

        IsSigning = true;
        RoleSignResult result;
        try
        {
            result = await Task.Run(() => signService.SignOneAsync(account));
        }
        catch (Exception e)
        {
            NoticeRaised?.Invoke(this, new Notice(NoticeKind.Error, "签到失败", e.Message));
            return;
        }
        finally
        {
            IsSigning = false;
        }

        NoticeRaised?.Invoke(this, result.Outcome switch
        {
            RoleSignOutcome.Signed => new Notice(NoticeKind.Success, "签到成功", $"{account.RoleName} 今天已签到。"),
            RoleSignOutcome.AlreadySigned => new Notice(NoticeKind.Info, "今天已签到", $"{account.RoleName} 今天已经签过了。"),
            RoleSignOutcome.LoginExpired => new Notice(NoticeKind.Error, "登录已失效", "请重新登录后再签到。"),
            _ => new Notice(NoticeKind.Error, "签到失败", result.Message + "。"),
        });

        if (result.Outcome == RoleSignOutcome.LoginExpired)
        {
            LoginExpired?.Invoke(this, EventArgs.Empty);
            return;
        }

        await ShowAsync(account, force: true);
    }

    public void PreviousMonth() => SetMonth(_month.AddMonths(-1));

    public void NextMonth() => SetMonth(_month.AddMonths(1));

    public void ThisMonth() => SetMonth(SignMonth.Of(time.GetUtcNow()));

    private void SetMonth(SignMonth month)
    {
        _month = month;
        ApplyMonth();
    }

    private void Reset()
    {
        _records = Array.Empty<SignRecord>();
        _statusAt = null;
        HasStatus = false;
        IsLoadingStatus = false;
        ShowStatusError = false;
        SignedToday = false;
        Cells = Array.Empty<SignRewardItem>();
        SummaryText = "";
        MonthItems = Array.Empty<SignTotalItem>();
        TotalItems = Array.Empty<SignTotalItem>();
        TotalCaption = "";
    }

    private void ShowFailure(string reason)
    {
        if (HasStatus)
        {
            NoticeRaised?.Invoke(this, new Notice(NoticeKind.Error, "读取签到状态失败", reason));
            return;
        }

        StatusErrorText = reason;
        ShowStatusError = true;
    }

    private void ApplyStatus(SignStatus status)
    {
        var cells = SignStats.Calendar(status).Select(c => new SignRewardItem(c)).ToList();
        LoadIcons(cells);
        Cells = cells;
        SummaryText = SignStats.Summary(status);
        SignedToday = status.SignedToday;
        HasStatus = true;
        ShowStatusError = false;
    }

    private async Task LoadRecordsAsync(int version)
    {
        if (_account is not { } account)
        {
            return;
        }

        IReadOnlyList<SignRecord> records;
        try
        {
            records = await Task.Run(() => recordStore.GetAll(account.UserId, account.RoleId));
        }
        catch (Exception)
        {
            return;
        }

        if (version != _version)
        {
            return;
        }

        _records = records;
        var totals = SignStats.Sum(records).Select(t => new SignTotalItem(t)).ToList();
        LoadIcons(totals);
        TotalItems = totals;
        TotalCaption = SignStats.TotalCaption(records);
        ApplyMonth();
    }

    // 月份限制在最早有记录的月份和本月之间
    private void ApplyMonth()
    {
        var current = SignMonth.Of(time.GetUtcNow());
        var first = SignStats.FirstMonth(_records) is { } earliest && earliest.CompareTo(current) < 0 ? earliest : current;
        if (_month.CompareTo(first) < 0)
        {
            _month = first;
        }
        else if (_month.CompareTo(current) > 0)
        {
            _month = current;
        }

        MonthLabel = _month.Label;
        CanPreviousMonth = _month.CompareTo(first) > 0;
        CanNextMonth = _month.CompareTo(current) < 0;
        IsNotThisMonth = _month != current;

        var items = SignStats.SumMonth(_records, _month).Select(t => new SignTotalItem(t)).ToList();
        LoadIcons(items);
        MonthItems = items;
        ShowMonthEmpty = items.Count == 0;
    }

    private void LoadIcons(IEnumerable<IIconItem> items)
    {
        foreach (var item in items)
        {
            _ = LoadIconAsync(item);
        }
    }

    // 图标下载失败时保留占位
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
