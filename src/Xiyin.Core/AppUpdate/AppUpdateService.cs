using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Xiyin.Core.Storage;

namespace Xiyin.Core.AppUpdate;

public interface IAppReleaseSource
{
    // 读不到（网络、仓库不可访问、内容不对）时为 null
    Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken = default);
}

// 从仓库的 Releases 读最新正式版
public sealed class GitHubReleaseSource(HttpClient http, string? latestUrl = null) : IAppReleaseSource
{
    public const string LatestUrl = "https://api.github.com/repos/Chronofree/Xiyin/releases/latest";
    public const string ReleasesPage = "https://github.com/Chronofree/Xiyin/releases";

    public async Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, latestUrl ?? LatestUrl);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Xiyin", "1.0"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return AppReleaseParser.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            return null;
        }
    }
}

public enum AppUpdateState
{
    UpToDate,
    Available,
    Failed,
}

public sealed record AppUpdateCheck(AppUpdateState State, AppRelease? Release, DateTimeOffset CheckedAt);

// 新版本第一次启动时弹出的更新说明
public sealed record AppUpdateNotes(Version Version, string Notes);

public interface IAppUpdateService
{
    Version Current { get; }

    // 本次运行最近一次检查的结果
    AppUpdateCheck? Last { get; }

    bool AutoCheck { get; set; }

    // 打开了自动检查，且距上次检查超过 24 小时
    bool ShouldAutoCheck();

    Task<AppUpdateCheck> CheckAsync(CancellationToken cancellationToken = default);

    // 自动检查发现的新版本要不要弹出：被忽略的版本不弹
    bool ShouldPrompt(AppUpdateCheck check);

    // 忽略这个版本；更新的版本照常提醒
    void Ignore(Version version);

    // 距上次检查不到 1 分钟时还要等多久，否则为 0
    TimeSpan ManualWait();

    // 安装前保存，新版本启动后读取
    void SaveNotes(AppRelease release);

    // 当前就是保存说明的那个版本时返回并清除；其他情况清除过期的说明
    AppUpdateNotes? TakeNotes();
}

public sealed class AppUpdateService(
    IAppReleaseSource source,
    ISettingStore settings,
    TimeProvider time,
    Version current) : IAppUpdateService
{
    public static readonly TimeSpan AutoInterval = TimeSpan.FromHours(24);
    public static readonly TimeSpan ManualInterval = TimeSpan.FromMinutes(1);

    private DateTimeOffset? _lastRequest;

    public Version Current { get; } = current;

    public AppUpdateCheck? Last { get; private set; }

    public bool AutoCheck
    {
        get => settings.Get(SettingKeys.AppUpdateAutoCheck) != "0";
        set => settings.Set(SettingKeys.AppUpdateAutoCheck, value ? "1" : "0");
    }

    public bool ShouldAutoCheck()
    {
        if (!AutoCheck)
        {
            return false;
        }

        return !DateTimeOffset.TryParse(settings.Get(SettingKeys.AppUpdateLastCheck), CultureInfo.InvariantCulture, DateTimeStyles.None, out var last)
            || time.GetUtcNow() - last >= AutoInterval;
    }

    public async Task<AppUpdateCheck> CheckAsync(CancellationToken cancellationToken = default)
    {
        _lastRequest = time.GetUtcNow();
        var release = await source.GetLatestAsync(cancellationToken);
        var now = time.GetUtcNow();
        var check = release is null
            ? new AppUpdateCheck(AppUpdateState.Failed, null, now)
            : new AppUpdateCheck(release.Version > Current ? AppUpdateState.Available : AppUpdateState.UpToDate, release, now);
        if (check.State != AppUpdateState.Failed)
        {
            settings.Set(SettingKeys.AppUpdateLastCheck, now.ToString("O", CultureInfo.InvariantCulture));
        }

        Last = check;
        return check;
    }

    public bool ShouldPrompt(AppUpdateCheck check) =>
        check is { State: AppUpdateState.Available, Release: { } release }
        && AppVersions.Parse(settings.Get(SettingKeys.AppUpdateIgnored)) != release.Version;

    public void Ignore(Version version) => settings.Set(SettingKeys.AppUpdateIgnored, AppVersions.Display(version));

    public TimeSpan ManualWait()
    {
        if (_lastRequest is not { } last)
        {
            return TimeSpan.Zero;
        }

        var wait = ManualInterval - (time.GetUtcNow() - last);
        return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
    }

    public void SaveNotes(AppRelease release)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("version", AppVersions.Display(release.Version));
            writer.WriteString("notes", release.Notes);
            writer.WriteEndObject();
        }

        settings.Set(SettingKeys.AppUpdateNotes, Encoding.UTF8.GetString(stream.ToArray()));
    }

    public AppUpdateNotes? TakeNotes()
    {
        var json = settings.Get(SettingKeys.AppUpdateNotes);
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        AppUpdateNotes? notes = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String
                && AppVersions.Parse(v.GetString()) is { } version
                && root.TryGetProperty("notes", out var n) && n.ValueKind == JsonValueKind.String)
            {
                notes = new AppUpdateNotes(version, n.GetString() ?? "");
            }
        }
        catch (JsonException)
        {
        }

        // 更新失败回到旧版本时留着，下次更新成功再弹
        if (notes is not null && notes.Version > Current)
        {
            return null;
        }

        settings.Set(SettingKeys.AppUpdateNotes, "");
        return notes?.Version == Current ? notes : null;
    }
}
