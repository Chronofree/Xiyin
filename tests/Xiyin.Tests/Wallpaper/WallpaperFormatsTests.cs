using Xiyin.Core.Wallpaper;

namespace Xiyin.Tests.Wallpaper;

public sealed class WallpaperFormatsTests
{
    [Theory]
    [InlineData(@"D:\壁纸\海边.jpg")]
    [InlineData(@"D:\壁纸\海边.JPEG")]
    [InlineData(@"D:\壁纸\海边.png")]
    [InlineData(@"D:\壁纸\海边.webp")]
    [InlineData(@"D:\壁纸\海边.bmp")]
    public void 图片扩展名_是图片_不是视频(string path)
    {
        Assert.True(WallpaperFormats.IsImage(path));
        Assert.False(WallpaperFormats.IsVideo(path));
    }

    [Theory]
    [InlineData(@"D:\视频\海边.mp4")]
    [InlineData(@"D:\视频\海边.MP4")]
    [InlineData(@"D:\视频\海边.m4v")]
    [InlineData(@"D:\视频\海边.mov")]
    [InlineData(@"D:\视频\海边.wmv")]
    [InlineData(@"D:\视频\海边.mkv")]
    public void 视频扩展名_是视频_不是图片(string path)
    {
        Assert.True(WallpaperFormats.IsVideo(path));
        Assert.False(WallpaperFormats.IsImage(path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"D:\文档\说明.txt")]
    [InlineData(@"D:\壁纸\没有扩展名")]
    public void 其他情况_既不是图片也不是视频(string? path)
    {
        Assert.False(WallpaperFormats.IsImage(path));
        Assert.False(WallpaperFormats.IsVideo(path));
    }
}