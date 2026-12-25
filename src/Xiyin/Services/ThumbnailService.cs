using Windows.Foundation;
using Windows.Graphics.Imaging;
using Xiyin.Core.Logging;
using Xiyin.Core.Screenshot;
using Xiyin.Core.Storage;

namespace Xiyin.Services;

public sealed class ThumbnailService(DataPaths paths, TimeProvider time)
{
    private const float JpegQuality = 0.85f;

    private readonly SemaphoreSlim _gate = new(2, 2);

    public string CacheDirectory => paths.ScreenshotThumbnailDirectory;

    public string PathFor(ScreenshotItem item) => ThumbnailCache.PathFor(CacheDirectory, item);

    public async Task<string?> GetAsync(ScreenshotItem item, CancellationToken token)
    {
        var target = PathFor(item);
        if (File.Exists(target))
        {
            CacheFiles.MarkUsed(target, time.GetUtcNow());
            return target;
        }

        for (var retries = 0; ; retries++)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            bool generated;
            try
            {
                if (File.Exists(target))
                {
                    return target;
                }

                generated = await Task.Run(() => GenerateAsync(item.FilePath, target), CancellationToken.None)
                    .ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }

            if (generated)
            {
                return target;
            }

            if (!ThumbnailRetry.ShouldRetry(item.LastWriteUtc, time.GetUtcNow(), retries))
            {
                return null;
            }

            await Task.Delay(ThumbnailRetry.Delay, token).ConfigureAwait(false);
        }
    }

    public void CleanUp(IReadOnlyList<ScreenshotItem> items) => _ = Task.Run(() =>
    {
        try
        {
            ThumbnailCache.DeleteStale(CacheDirectory, items);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning("截图", "清理缩略图失败", e);
        }
    });

    private static async Task<bool> GenerateAsync(string source, string target)
    {
        var temp = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                using var inputStream = input.AsRandomAccessStream();
                var decoder = await BitmapDecoder.CreateAsync(inputStream);
                if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0)
                {
                    return false;
                }

                var width = Math.Min((uint)ThumbnailCache.Width, decoder.PixelWidth);
                var height = (uint)Math.Max(1, Math.Round((double)decoder.PixelHeight * width / decoder.PixelWidth));
                var transform = new BitmapTransform
                {
                    ScaledWidth = width,
                    ScaledHeight = height,
                    InterpolationMode = BitmapInterpolationMode.Fant,
                };

                using var bitmap = await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Ignore,
                    transform,
                    ExifOrientationMode.IgnoreExifOrientation,
                    ColorManagementMode.DoNotColorManage);

                var options = new BitmapPropertySet
                {
                    { "ImageQuality", new BitmapTypedValue(JpegQuality, PropertyType.Single) },
                };
                using var outputStream = output.AsRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, outputStream, options);
                encoder.SetSoftwareBitmap(bitmap);
                await encoder.FlushAsync();
            }

            File.Move(temp, target, overwrite: true);
            return true;
        }
        catch (Exception e)
        {
            // 文件正在写入、被占用、格式不支持
            Log.Warning("截图", $"生成缩略图失败：{Path.GetFileName(source)}", e);
            TryDelete(temp);
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 下次清理
        }
    }
}