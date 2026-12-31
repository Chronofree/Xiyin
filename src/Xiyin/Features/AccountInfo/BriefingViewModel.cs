using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Xiyin.Core.Community;
using Xiyin.Core.Game;

namespace Xiyin.Features.AccountInfo;

// 账号信息页的“简报”视图
public sealed partial class BriefingViewModel(
    IBriefingService briefings,
    CommunityImageCache images,
    TimeProvider time) : ObservableObject
{
    private const int IconDecodeWidth = 80;
    private const string ExpiredText = "登录已失效，重新登录后才能读取简报。";

    private CommunityAccount? _account;
    private IReadOnlyList<BriefingRecord> _records = Array.Empty<BriefingRecord>();
    private BriefingRecord? _record;
    private string? _error;
    private int _version;

    // 四种资源的图标每期都一样，读过一次就重复使用
    private readonly Dictionary<string, BitmapImage> _icons = [];

    public event EventHandler<Notice>? NoticeRaised;

    public event EventHandler? LoginExpired;

    // 换好一期的内容之后触发，页面这时播放动画
    public event EventHandler? RecordShown;

    private BriefingKind Kind => BriefingKinds.All[Math.Clamp(KindIndex, 0, BriefingKinds.All.Count - 1)];

    // ===== 种类和期数 =====

    [ObservableProperty]
    public partial int KindIndex { get; set; }

    partial void OnKindIndexChanged(int value)
    {
        if (_account is not null)
        {
            _ = LoadRecordsAsync(++_version, keepIndex: null);
        }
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

    [ObservableProperty]
    public partial IReadOnlyList<BriefingResourceItem> Resources { get; set; } = Array.Empty<BriefingResourceItem>();

    // ===== 显示 =====

    // force：不管上次什么时候读过，都重新读
    public async Task ShowAsync(CommunityAccount account, bool force)
    {
        var changed = _account is null || CommunityViewSettings.KeyOf(_account) != CommunityViewSettings.KeyOf(account);
        _account = account;
        if (changed)
        {
            _error = null;
            await LoadRecordsAsync(++_version, keepIndex: null);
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
            stale = force || await Task.Run(() => briefings.NeedsRefresh(account, time.GetUtcNow()));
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
        _records = Array.Empty<BriefingRecord>();
        _record = null;
        _error = null;
        PeriodLabels = Array.Empty<string>();
        SelectedPeriodIndex = -1;
        HasPeriods = false;
        Caption = "";
        Resources = Array.Empty<BriefingResourceItem>();
        UpdateState();
    }

    public void SelectPeriod(int index)
    {
        if (index < 0 || index >= _records.Count || index == SelectedPeriodIndex)
        {
            return;
        }

        SelectedPeriodIndex = index;
        ApplyRecord(_records[index]);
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
            result = await Task.Run(() => briefings.RefreshAsync(account));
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

        // 部分失败时已取到的也存了，先重新读本地；正在看往期时仍停在那一期
        var keep = SelectedPeriodIndex > 0 && SelectedPeriodIndex < _records.Count ? _records[SelectedPeriodIndex].Index : (int?)null;
        await LoadRecordsAsync(++_version, keepIndex: keep);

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

    // keepIndex：仍显示这一期；为 null 时显示最新一期
    private async Task LoadRecordsAsync(int version, int? keepIndex)
    {
        if (_account is not { } account)
        {
            return;
        }

        var kind = Kind;
        IReadOnlyList<BriefingRecord> records;
        try
        {
            records = await Task.Run(() => briefings.GetRecords(account, kind));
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

        _records = records;
        PeriodLabels = records.Select(BriefingText.PeriodLabel).ToList();
        HasPeriods = records.Count > 0;

        SelectedPeriodIndex = -1;
        if (records.Count == 0)
        {
            _record = null;
            Caption = "";
            Resources = Array.Empty<BriefingResourceItem>();
            UpdateState();
            return;
        }

        var index = keepIndex is { } keep ? Math.Max(0, records.ToList().FindIndex(r => r.Index == keep)) : 0;
        SelectedPeriodIndex = index;
        ApplyRecord(records[index]);
    }

    private void ApplyRecord(BriefingRecord record)
    {
        _record = record;
        Caption = BriefingText.Caption(record, time.GetUtcNow(), time.LocalTimeZone);

        var data = BriefingParser.Read(record.Json);
        var shown = new List<(BriefingResourceInfo Info, BriefingResource Resource)>();
        foreach (var info in BriefingResources.All)
        {
            if (data?.Resources.FirstOrDefault(r => r.Type == info.Type) is { } resource)
            {
                shown.Add((info, resource));
            }
        }

        // 资源种类没变时沿用原来的卡片，只换里面的内容
        if (!shown.Select(s => s.Info.Type).SequenceEqual(Resources.Select(r => r.Type)))
        {
            Resources = shown.Select(s => new BriefingResourceItem(s.Info)).ToList();
            foreach (var item in Resources)
            {
                _ = LoadIconAsync(item);
            }
        }

        var previous = BriefingComparison.Previous(_records, record) is { } last ? BriefingParser.Read(last.Json) : null;
        for (var i = 0; i < shown.Count; i++)
        {
            var resource = shown[i].Resource;
            var previousTotal = previous?.Resources.FirstOrDefault(r => r.Type == resource.Type)?.Total;
            Resources[i].Show(resource, BriefingComparison.Text(record, resource, previousTotal));
        }

        UpdateState();
        RecordShown?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateState()
    {
        ShowLoading = !HasPeriods && IsRefreshing;
        ShowError = !HasPeriods && !IsRefreshing && _error is not null;
        ShowNoPeriods = !HasPeriods && !IsRefreshing && _error is null;
        ShowNoRecord = HasPeriods && _record is not null && Resources.Count == 0;
        ShowContent = HasPeriods && Resources.Count > 0;
        ErrorText = _error ?? "";
    }

    // 图标下载失败时显示简短名称
    private async Task LoadIconAsync(IIconItem item)
    {
        if (_icons.TryGetValue(item.IconUrl, out var loaded))
        {
            item.Icon = loaded;
            return;
        }

        var path = await images.GetAsync(item.IconUrl);
        if (path is null)
        {
            return;
        }

        try
        {
            var icon = new BitmapImage { DecodePixelWidth = IconDecodeWidth, UriSource = new Uri(path) };
            icon.ImageFailed += (_, _) => _icons.Remove(item.IconUrl);
            _icons[item.IconUrl] = icon;
            item.Icon = icon;
        }
        catch (Exception)
        {
            // 图片文件损坏时保留占位
        }
    }
}
