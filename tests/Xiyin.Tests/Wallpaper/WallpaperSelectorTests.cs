using Xiyin.Core.Wallpaper;

namespace Xiyin.Tests.Wallpaper;

public sealed class WallpaperSelectorTests
{
    private const string OfficialImage = @"C:\缓存\官方第一帧.webp";
    private const string OfficialVideo = @"C:\缓存\官方视频.mp4";
    private const string CustomImage = @"D:\壁纸\海边.jpg";
    private const string CustomVideo = @"D:\视频\海边.mp4";
    private const string CustomFrame = @"C:\缓存\自选第一帧.jpg";
    private const string OfficialSlogan = @"C:\缓存\slogan\标题.png";

    private static readonly HashSet<string> ExistingFiles = [CustomImage, CustomVideo, @"D:\文档\说明.txt"];

    private static bool Exists(string path) => ExistingFiles.Contains(path);

    private static WallpaperDisplay Select(
        WallpaperOptions options,
        string? officialVideo = OfficialVideo,
        string? customFrame = CustomFrame) =>
        WallpaperSelector.Select(options, OfficialImage, officialVideo, customFrame, Exists);

    // ===== 官方当期 =====

    [Fact]
    public void 官方_视频已下载_显示第一帧并播放视频()
    {
        Assert.Equal(new WallpaperDisplay(OfficialImage, OfficialVideo), Select(new WallpaperOptions()));
    }

    [Fact]
    public void 官方_视频还没下载完_只显示第一帧()
    {
        Assert.Equal(new WallpaperDisplay(OfficialImage, null), Select(new WallpaperOptions(), officialVideo: null));
    }

    [Fact]
    public void 官方_关闭播放视频壁纸_只显示第一帧()
    {
        Assert.Equal(new WallpaperDisplay(OfficialImage, null), Select(new WallpaperOptions(PlayVideo: false)));
    }

    [Fact]
    public void 来源是官方_但留着以前选过的自选文件_仍然用官方()
    {
        var options = new WallpaperOptions(WallpaperSource.Official, CustomImage);

        Assert.Equal(new WallpaperDisplay(OfficialImage, OfficialVideo), Select(options));
    }

    // ===== 自选图片 =====

    [Fact]
    public void 自选图片_只显示这张图片()
    {
        var options = new WallpaperOptions(WallpaperSource.Custom, CustomImage);

        Assert.Equal(new WallpaperDisplay(CustomImage, null), Select(options));
    }

    // ===== 自选视频 =====

    [Fact]
    public void 自选视频_已取出第一帧_显示第一帧并播放视频()
    {
        var options = new WallpaperOptions(WallpaperSource.Custom, CustomVideo);

        Assert.Equal(new WallpaperDisplay(CustomFrame, CustomVideo), Select(options));
    }

    [Fact]
    public void 自选视频_关闭播放视频壁纸_只显示第一帧()
    {
        var options = new WallpaperOptions(WallpaperSource.Custom, CustomVideo, PlayVideo: false);

        Assert.Equal(new WallpaperDisplay(CustomFrame, null), Select(options));
    }

    [Fact]
    public void 自选视频_第一帧还没取出来_暂时显示官方第一帧()
    {
        var options = new WallpaperOptions(WallpaperSource.Custom, CustomVideo);

        Assert.Equal(new WallpaperDisplay(OfficialImage, CustomVideo), Select(options, customFrame: null));
    }

    // ===== 自选文件不能用时退回官方 =====

    [Theory]
    [InlineData(null)]                  // 选了“自选”但还没选文件
    [InlineData(@"D:\壁纸\已删除.jpg")]  // 文件被删了
    [InlineData(@"D:\文档\说明.txt")]    // 格式不支持
    public void 自选文件不能用_退回官方壁纸(string? customPath)
    {
        var options = new WallpaperOptions(WallpaperSource.Custom, customPath);

        Assert.Equal(new WallpaperDisplay(OfficialImage, OfficialVideo), Select(options));
    }

    // ===== 宣传标题图 =====

    private static string? SloganOf(WallpaperOptions options, string? officialImage = OfficialImage) =>
        WallpaperSelector.Select(options, officialImage, OfficialVideo, CustomFrame, Exists, OfficialSlogan).SloganPath;

    [Fact]
    public void 标题图_官方壁纸时显示()
    {
        Assert.Equal(OfficialSlogan, SloganOf(new WallpaperOptions()));
    }

    [Fact]
    public void 标题图_关闭播放视频壁纸_仍然显示()
    {
        Assert.Equal(OfficialSlogan, SloganOf(new WallpaperOptions(PlayVideo: false)));
    }

    [Theory]
    [InlineData(CustomImage)]
    [InlineData(CustomVideo)]
    public void 标题图_自选壁纸时不显示(string customPath)
    {
        Assert.Null(SloganOf(new WallpaperOptions(WallpaperSource.Custom, customPath)));
    }

    [Fact]
    public void 标题图_自选文件不能用退回官方时显示()
    {
        Assert.Equal(OfficialSlogan, SloganOf(new WallpaperOptions(WallpaperSource.Custom, @"D:\壁纸\已删除.jpg")));
    }

    [Fact]
    public void 标题图_官方第一帧还没有时不显示()
    {
        Assert.Null(SloganOf(new WallpaperOptions(), officialImage: null));
    }
}