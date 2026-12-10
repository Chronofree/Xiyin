using System.Diagnostics;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;

namespace Xiyin.Features.Screenshot;

public sealed record FullImage(BitmapImage Image, int DecodedWidth, int NaturalWidth);

public static class ScreenshotImages
{
    public const int MaxDecodeWidth = 3840;

    public static async Task<BitmapImage?> LoadFileAsync(string path, int decodeWidth)
    {
        try
        {
            using var file = OpenRead(path);
            using var stream = file.AsRandomAccessStream();
            var bitmap = new BitmapImage
            {
                DecodePixelWidth = decodeWidth,
                DecodePixelType = DecodePixelType.Physical,
            };
            await bitmap.SetSourceAsync(stream);
            return bitmap;
        }
        catch (Exception e)
        {
            Debug.WriteLine($"[汐音·截图] 读取缩略图失败：{e.Message}");
            return null;
        }
    }

    public static async Task<FullImage?> LoadFullAsync(string path, double areaWidth, double areaHeight, double scale)
    {
        try
        {
            using var file = OpenRead(path);
            using var stream = file.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var naturalWidth = (int)decoder.PixelWidth;
            var naturalHeight = (int)decoder.PixelHeight;
            if (naturalWidth == 0 || naturalHeight == 0)
            {
                return null;
            }

            var fit = Math.Min(areaWidth, areaHeight * naturalWidth / naturalHeight) * scale;
            var width = (int)Math.Clamp(Math.Ceiling(fit), 1.0, Math.Min(naturalWidth, MaxDecodeWidth));

            stream.Seek(0);
            var bitmap = new BitmapImage
            {
                DecodePixelWidth = width,
                DecodePixelType = DecodePixelType.Physical,
            };
            await bitmap.SetSourceAsync(stream);
            return new FullImage(bitmap, width, naturalWidth);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"[汐音·截图] 读取原图失败：{Path.GetFileName(path)}：{e.Message}");
            return null;
        }
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}