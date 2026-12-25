using System.Globalization;
using Xiyin.Core.Logging;
using Xiyin.Core.Resource;
using Xiyin.Core.Wallpaper;

namespace Xiyin.Core.Storage;

public interface ICacheAutoCleaner
{
    bool Enabled { get; set; }

    // 打开了自动清理，且距上次超过 24 小时时清理；没到时间返回 null
    CacheClearResult? RunIfDue();
}

// 每天删一次长期没用过的缓存
public sealed class CacheAutoCleaner(
    DataPaths paths,
    ISettingStore settings,
    IWallpaperSettings wallpapers,
    TimeProvider time) : ICacheAutoCleaner
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);

    public bool Enabled
    {
        get => settings.Get(SettingKeys.CacheAutoClean) != "0";
        set
        {
            // 关闭期间没有使用记录，重新打开时从现在算起
            if (value && !Enabled)
            {
                SetTime(SettingKeys.CacheAutoCleanSince, time.GetUtcNow());
            }

            settings.Set(SettingKeys.CacheAutoClean, value ? "1" : "0");
        }
    }

    public CacheClearResult? RunIfDue()
    {
        if (!Enabled)
        {
            return null;
        }

        var now = time.GetUtcNow();
        if (GetTime(SettingKeys.CacheAutoCleanLast) is { } last && last <= now && now - last < Interval)
        {
            return null;
        }

        var result = Run(now);
        SetTime(SettingKeys.CacheAutoCleanLast, now);
        if (result.FreedBytes > 0)
        {
            Log.Info("缓存", $"自动清理了 {ResourceText.Size(result.FreedBytes)}");
        }

        return result;
    }

    private CacheClearResult Run(DateTimeOffset now)
    {
        var usesOfficial = WallpaperSelector.UsesOfficial(wallpapers.Get(), File.Exists);
        if (usesOfficial)
        {
            SetTime(SettingKeys.CacheWallpaperUsed, now);
        }

        // 第一次运行时还没有使用记录，从现在算起
        if (GetTime(SettingKeys.CacheAutoCleanSince) is not { } since || since > now)
        {
            SetTime(SettingKeys.CacheAutoCleanSince, now);
            return CacheClearResult.Empty;
        }

        var cutoff = now - KeepFor;
        if (since > cutoff)
        {
            return CacheClearResult.Empty;
        }

        var result = CacheFiles.Delete(paths.CommunityImageDirectory, cutoff)
            .Add(CacheFiles.Delete(paths.ScreenshotThumbnailDirectory, cutoff));

        // 正在显示的壁纸不删；换期、换自选视频时旧文件由壁纸服务立即删除
        if (usesOfficial)
        {
            return result.Add(CacheFiles.Delete(paths.VideoFrameCacheDirectory, cutoff));
        }

        return GetTime(SettingKeys.CacheWallpaperUsed) is { } used && used > cutoff
            ? result
            : result.Add(CacheFiles.Delete(paths.WallpaperCacheDirectory, cutoff));
    }

    private DateTimeOffset? GetTime(string key) =>
        DateTimeOffset.TryParse(settings.Get(key), CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ? value : null;

    private void SetTime(string key, DateTimeOffset value) =>
        settings.Set(key, value.ToString("O", CultureInfo.InvariantCulture));
}
