using System.Diagnostics;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Storage;
using Xiyin.Core.Common;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;
using Xiyin.Core.Theming;
using Xiyin.Core.Wallpaper;

namespace Xiyin.Services;

/// <summary>要显示的静态图。Colors 为 null 表示颜色还没读，读好后由 ColorsChanged 通知</summary>
public sealed record WallpaperImage(string? Path, WallpaperColors? Colors);

/// <summary>
/// 壁纸服务：决定显示哪张静态图、播放哪个视频；下载官方当期壁纸，取自选视频的第一帧。
/// 显示规则在 Core 的 WallpaperSelector 里，这里只负责准备文件、发出事件
/// </summary>
public sealed class WallpaperService(
    IWallpaperSettings settings,
    IOfficialWallpaperSource official,
    WallpaperCache cache,
    DataPaths paths)
{
    private const uint AccentSampleWidth = 64;

    private const string SloganFolder = "slogan";

    private int _version;

    // 读过的壁纸颜色，来回切换时不用再读；文件改过就重新读
    private readonly Dictionary<(string Path, DateTime Modified), WallpaperColors> _knownColors = [];

    public event EventHandler<WallpaperImage>? ImageChanged;

    public event EventHandler<string?>? VideoChanged;

    // 第一张图的主题色和明暗；之后换图时颜色随 ImageChanged 一起给
    public event EventHandler<WallpaperColors>? ColorsChanged;

    public event EventHandler<string?>? SloganChanged;

    public string? CurrentImagePath { get; private set; }

    public string? CurrentVideoPath { get; private set; }

    public WallpaperColors CurrentColors { get; private set; } = new();

    public string? CurrentSloganPath { get; private set; }

    // 标题图单独放在子文件夹，不和第一帧、视频混在一起
    private WallpaperCache SloganCache => cache.Subfolder(SloganFolder);

    public event EventHandler? ManualPauseChanged;

    public bool IsManuallyPaused => settings.Get().ManuallyPaused;

    public void SetManuallyPaused(bool paused)
    {
        var options = settings.Get();
        if (options.ManuallyPaused == paused)
        {
            return;
        }

        settings.Save(options with { ManuallyPaused = paused });
        ManualPauseChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task RefreshAsync() => RefreshCoreAsync(failures: 0);

    // failures：取官方壁纸已经连续失败的次数
    private async Task RefreshCoreAsync(int failures)
    {
        var version = ++_version;
        var options = settings.Get();

        var officialImage = FindCachedOfficial(WallpaperFormats.IsImage);
        var officialVideo = FindCachedOfficial(WallpaperFormats.IsVideo);
        var officialSlogan = SloganCache.FindLatest();
        var customVideo = UsableCustomVideo(options);
        var customFrame = customVideo is null ? null : ExistingCustomFrame(customVideo);

        Show(options, officialImage, officialVideo, customFrame, officialSlogan);

        if (customVideo is not null && customFrame is null)
        {
            customFrame = await ExtractCustomFrameAsync(customVideo);
            if (version != _version)
            {
                return;
            }

            Show(options, officialImage, officialVideo, customFrame, officialSlogan);
        }

        if (options.Source == WallpaperSource.Custom && IsUsableCustomFile(options.CustomPath))
        {
            return;
        }

        var current = await official.GetCurrentAsync();
        if (version != _version)
        {
            return;
        }

        if (current is null)
        {
            RetryLater(version, failures);
            return;
        }

        if (current.ImageUrl is not { } imageUrl)
        {
            return;
        }

        var image = await cache.GetOrDownloadAsync(imageUrl);
        if (version != _version)
        {
            return;
        }

        if (image is null)
        {
            Log.Warning("壁纸", "第一帧下载失败");
            RetryLater(version, failures);
            return;
        }

        var video = current.VideoUrl is { } videoUrl ? cache.TryGetCached(videoUrl) : null;
        var slogan = current.SloganUrl is { } sloganUrl ? SloganCache.TryGetCached(sloganUrl) : null;
        Show(options, image, video, customFrame: null, slogan);
        DeleteOldFiles(current);

        if (slogan is null && current.SloganUrl is { } missing)
        {
            slogan = await SloganCache.GetOrDownloadAsync(missing);
            if (version != _version)
            {
                return;
            }

            if (slogan is null)
            {
                Log.Warning("壁纸", "标题图下载失败，这次不显示");
            }
            else
            {
                Show(options, image, video, customFrame: null, slogan);
            }
        }

        SloganCache.DeleteAllExcept(new[] { current.SloganUrl }.OfType<string>().ToArray());

        if (video is null && options.PlayVideo && current.VideoUrl is { } url)
        {
            Log.Info("壁纸", "开始下载视频");
            var watch = Stopwatch.StartNew();

            video = await cache.GetOrDownloadAsync(url);
            if (version != _version)
            {
                return;
            }

            if (video is null)
            {
                Log.Warning("壁纸", $"视频下载失败，用时 {watch.ElapsedMilliseconds} 毫秒，暂时只显示第一帧");
                return;
            }

            Log.Info("壁纸", $"视频已下载，{new FileInfo(video).Length / 1024 / 1024.0:0.0} MB，用时 {watch.ElapsedMilliseconds} 毫秒");
            Show(options, image, video, customFrame: null, slogan);

            // 刚换显示时旧视频可能还没放开，这时再删一次
            DeleteOldFiles(current);
        }
    }

    // 换期后只保留当期的第一帧和视频
    private void DeleteOldFiles(OfficialWallpaper current) =>
        cache.DeleteAllExcept(new[] { current.ImageUrl, current.VideoUrl }.OfType<string>().ToArray());

    // 过一会儿再取一次；期间换了壁纸设置就不再重试
    private void RetryLater(int version, int failures)
    {
        var next = failures + 1;
        if (RetryDelays.After(next) is not { } delay)
        {
            Log.Warning("壁纸", "多次没取到官方壁纸，等下次启动再试");
            return;
        }

        Log.Info("壁纸", $"{delay.TotalMinutes:0} 分钟后再取官方壁纸");
        _ = RetryAsync();

        async Task RetryAsync()
        {
            await Task.Delay(delay);
            if (version == _version)
            {
                await RefreshCoreAsync(next);
            }
        }
    }

    /// <summary>自选文件能用：文件存在，而且是支持的图片或视频</summary>
    public static bool IsUsableCustomFile(string? path) =>
        path is not null
        && File.Exists(path)
        && (WallpaperFormats.IsImage(path) || WallpaperFormats.IsVideo(path));

    // ===== 显示 =====

    private void Show(WallpaperOptions options, string? officialImage, string? officialVideo, string? customFrame, string? officialSlogan)
    {
        var display = WallpaperSelector.Select(options, officialImage, officialVideo, customFrame, File.Exists, officialSlogan);
        SetImage(display.ImagePath);
        SetVideo(display.VideoPath);
        SetSlogan(display.SloganPath);
    }

    private void SetSlogan(string? path)
    {
        if (path == CurrentSloganPath)
        {
            return;
        }

        CurrentSloganPath = path;
        SloganChanged?.Invoke(this, path);
    }

    private void SetImage(string? path)
    {
        if (path == CurrentImagePath)
        {
            return;
        }

        var hadImage = CurrentImagePath is not null;
        CurrentImagePath = path;

        if (hadImage && path is not null)
        {
            _ = ReplaceImageAsync(path);
            return;
        }

        ImageChanged?.Invoke(this, new WallpaperImage(path, null));
        _ = UpdateColorsAsync(path);
    }

    // 已经有图时先读颜色再通知：新图、主题色、深浅可以一起换
    private async Task ReplaceImageAsync(string path)
    {
        var colors = await GetColorsAsync(path);
        if (path != CurrentImagePath)
        {
            return;
        }

        CurrentColors = colors;
        ImageChanged?.Invoke(this, new WallpaperImage(path, colors));
    }

    private void SetVideo(string? path)
    {
        if (path == CurrentVideoPath)
        {
            return;
        }

        CurrentVideoPath = path;
        VideoChanged?.Invoke(this, path);
    }

    // ===== 自选视频的第一帧 =====

    private static string? UsableCustomVideo(WallpaperOptions options) =>
        options.Source == WallpaperSource.Custom
        && options.CustomPath is { } path
        && File.Exists(path)
        && WallpaperFormats.IsVideo(path)
            ? path
            : null;

    private string FramePathFor(string videoPath)
    {
        var info = new FileInfo(videoPath);
        return VideoFrameCache.PathFor(paths.VideoFrameCacheDirectory, videoPath, info.LastWriteTimeUtc, info.Length);
    }

    private string? ExistingCustomFrame(string videoPath)
    {
        var framePath = FramePathFor(videoPath);
        return File.Exists(framePath) ? framePath : null;
    }

    private async Task<string?> ExtractCustomFrameAsync(string videoPath)
    {
        var framePath = FramePathFor(videoPath);
        var temp = framePath + ".tmp";

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(videoPath);
            var clip = await MediaClip.CreateFromFileAsync(file);
            var composition = new MediaComposition();
            composition.Clips.Add(clip);

            var size = clip.GetVideoEncodingProperties();
            using var frame = await composition.GetThumbnailAsync(
                TimeSpan.Zero, (int)size.Width, (int)size.Height, VideoFramePrecision.NearestFrame);

            Directory.CreateDirectory(paths.VideoFrameCacheDirectory);
            await using (var output = File.Create(temp))
            {
                await frame.AsStreamForRead().CopyToAsync(output);
            }

            File.Move(temp, framePath, overwrite: true);

            // 只保留当前自选视频的第一帧
            VideoFrameCache.DeleteAllExcept(paths.VideoFrameCacheDirectory, framePath);
            return framePath;
        }
        catch (Exception ex)
        {
            // 视频损坏、格式不支持、缺少解码器
            Log.Warning("壁纸", "取自选视频第一帧失败", ex);
            try
            {
                File.Delete(temp);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {

            }

            return null;
        }
    }

    // ===== 取色 =====

    private async Task UpdateColorsAsync(string? path)
    {
        var colors = path is null ? new WallpaperColors() : await GetColorsAsync(path);

        if (path != CurrentImagePath || colors == CurrentColors)
        {
            return;
        }

        CurrentColors = colors;
        ColorsChanged?.Invoke(this, colors);
    }

    private async Task<WallpaperColors> GetColorsAsync(string path)
    {
        var key = (path, File.GetLastWriteTimeUtc(path));
        if (_knownColors.TryGetValue(key, out var known))
        {
            return known;
        }

        var colors = await ReadColorsAsync(path);
        if (colors.IsBright is not null)
        {
            _knownColors[key] = colors;
        }

        return colors;
    }

    private static async Task<WallpaperColors> ReadColorsAsync(string path)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            using var stream = await file.OpenReadAsync();
            var decoder = await BitmapDecoder.CreateAsync(stream);

            if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0)
            {
                return new WallpaperColors();
            }

            // 按原图比例算缩小后的高度
            var width = Math.Min(AccentSampleWidth, decoder.PixelWidth);
            var height = (uint)Math.Max(1, Math.Round((double)decoder.PixelHeight * width / decoder.PixelWidth));

            var transform = new BitmapTransform
            {
                ScaledWidth = width,
                ScaledHeight = height,
                InterpolationMode = BitmapInterpolationMode.Fant,
            };

            var pixelData = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Straight,
                transform,
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.DoNotColorManage);

            var pixels = pixelData.DetachPixelData();
            bool? isBright = null;
            if (WallpaperTone.Measure(pixels) is { } brightness)
            {
                isBright = WallpaperTone.IsBright(brightness);
                Log.Info("壁纸", $"平均亮度 {brightness:0.00}，算{(isBright.Value ? "亮" : "暗")}壁纸");
            }

            return new WallpaperColors(AccentExtractor.Extract(pixels), isBright);
        }
        catch (Exception ex)
        {
            // 文件被删、被占用、格式不支持
            Log.Warning("壁纸", "取色失败", ex);
            return new WallpaperColors();
        }
    }


    private string? FindCachedOfficial(Func<string, bool> isKind)
    {
        var directory = paths.WallpaperCacheDirectory;
        if (!Directory.Exists(directory))
        {
            return null;
        }

        return Directory.GetFiles(directory)
            .Where(isKind)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }
}