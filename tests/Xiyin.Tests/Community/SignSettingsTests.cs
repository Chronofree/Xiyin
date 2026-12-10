using Xiyin.Core.Community;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class SignSettingsTests
{
    private readonly InMemorySettingStore _store = new();
    private readonly SignSettings _settings;

    public SignSettingsTests() => _settings = new SignSettings(_store);

    [Fact]
    public void 自动签到默认打开()
    {
        Assert.True(_settings.GetAutoSign());

        _settings.SetAutoSign(false);

        Assert.False(_settings.GetAutoSign());
    }

    [Fact]
    public void 上次完成日期_没有时为null_能读回()
    {
        Assert.Null(_settings.GetLastDoneDay());

        _settings.SetLastDoneDay(new DateOnly(2026, 11, 20));

        Assert.Equal(new DateOnly(2026, 11, 20), _settings.GetLastDoneDay());
    }

    [Fact]
    public void 报告_写入再读回()
    {
        var time = new DateTimeOffset(2026, 11, 20, 0, 12, 0, TimeSpan.Zero);
        _settings.SetReport(new SignReport(time, [new SignFailure("漂泊者", true, "登录已失效")], Seen: false));

        var report = _settings.GetReport()!;

        Assert.Equal(time, report.Time);
        Assert.False(report.Seen);
        Assert.Equal(new SignFailure("漂泊者", true, "登录已失效"), Assert.Single(report.Failures));
    }

    [Fact]
    public void 报告格式不对_返回null()
    {
        Assert.Null(SignReportFormat.Read("not json"));
        Assert.Null(SignReportFormat.Read("{}"));
    }
}
