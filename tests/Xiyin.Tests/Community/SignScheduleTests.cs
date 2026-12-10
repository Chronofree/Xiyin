using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class SignScheduleTests
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);
    private static readonly TimeSpan Jitter = TimeSpan.FromMinutes(10);
    private static readonly DateOnly Nov20 = new(2026, 11, 20);

    private static DateTimeOffset At(int day, int hour, int minute) => new(2026, 11, day, hour, minute, 0, Cn);

    [Fact]
    public void 服务器日期按东八区算()
    {
        var utc = new DateTimeOffset(2026, 11, 19, 16, 30, 0, TimeSpan.Zero);

        Assert.Equal(Nov20, SignSchedule.ServerDay(utc));
        Assert.Equal(11, SignSchedule.ServerMonth(utc));
    }

    [Fact]
    public void 今天没签_已过0点05_立即()
    {
        var now = At(20, 10, 0);

        Assert.Equal(now, SignSchedule.NextRun(now, null, Jitter));
        Assert.Equal(now, SignSchedule.NextRun(now, Nov20.AddDays(-1), Jitter));
    }

    [Fact]
    public void 今天没签_还没到0点05_等到0点05加随机时间()
    {
        Assert.Equal(At(20, 0, 15), SignSchedule.NextRun(At(20, 0, 2), Nov20.AddDays(-1), Jitter));
    }

    [Fact]
    public void 今天已签_明天0点05加随机时间()
    {
        Assert.Equal(At(21, 0, 15), SignSchedule.NextRun(At(20, 10, 0), Nov20, Jitter));
    }

    [Fact]
    public void 记录的日期比今天晚_也算已签()
    {
        Assert.Equal(At(21, 0, 15), SignSchedule.NextRun(At(20, 10, 0), Nov20.AddDays(1), Jitter));
    }

    [Fact]
    public void 跨月_月底签完_下次是下个月1日()
    {
        var now = new DateTimeOffset(2026, 11, 30, 23, 0, 0, Cn);

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 0, 15, 0, Cn), SignSchedule.NextRun(now, new DateOnly(2026, 11, 30), Jitter));
    }

    [Fact]
    public void 随机时间在窗口内()
    {
        var random = new Random(1);
        for (var i = 0; i < 200; i++)
        {
            var jitter = SignSchedule.RandomJitter(random);
            Assert.InRange(jitter, TimeSpan.Zero, SignSchedule.WindowLength - TimeSpan.FromSeconds(1));
        }
    }
}
