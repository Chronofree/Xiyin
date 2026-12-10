using Xiyin.Core.Wallpaper;

namespace Xiyin.Tests.Wallpaper;

public sealed class VideoPlaybackPolicyTests
{
    [Fact]
    public void 默认状态_在主页_窗口可见_播放()
    {
        Assert.Equal(VideoAction.Play, VideoPlaybackPolicy.Decide(new VideoConditions()));
    }

    [Fact]
    public void 不在主页_暂停_保留播放器()
    {
        Assert.Equal(VideoAction.Pause, VideoPlaybackPolicy.Decide(new VideoConditions { IsOnHomePage = false }));
    }

    [Fact]
    public void 手动暂停优先_其他条件都满足也不播放()
    {
        Assert.Equal(VideoAction.Pause, VideoPlaybackPolicy.Decide(new VideoConditions { ManuallyPaused = true }));
    }

    [Theory]
    [InlineData("没有视频")]
    [InlineData("最小化或收到托盘")]
    [InlineData("游戏运行中")]
    [InlineData("节电模式")]
    [InlineData("关闭动画效果")]
    public void 长时间不需要视频_释放播放器(string situation)
    {
        Assert.Equal(VideoAction.Release, VideoPlaybackPolicy.Decide(Make(situation)));
    }

    [Theory]
    [InlineData("最小化或收到托盘")]
    [InlineData("游戏运行中")]
    public void 手动暂停时遇到要释放的情况_也释放(string situation)
    {
        var conditions = Make(situation) with { ManuallyPaused = true };

        Assert.Equal(VideoAction.Release, VideoPlaybackPolicy.Decide(conditions));
    }

    private static VideoConditions Make(string situation) => situation switch
    {
        "没有视频" => new VideoConditions { HasVideo = false },
        "最小化或收到托盘" => new VideoConditions { IsWindowVisible = false },
        "游戏运行中" => new VideoConditions { IsGameRunning = true },
        "节电模式" => new VideoConditions { IsEnergySaverOn = true },
        "关闭动画效果" => new VideoConditions { AnimationsEnabled = false },
        _ => throw new ArgumentOutOfRangeException(nameof(situation)),
    };
}