using Xiyin.Core.AppUpdate;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.AppUpdate;

public sealed class AppUpdateServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemorySettingStore _settings = new();
    private readonly Clock _time = new(Now);
    private readonly FakeSource _source = new();

    private AppUpdateService Create(string current = "0.5.0") =>
        new(_source, _settings, _time, Version.Parse(current));

    private static AppRelease Release(string version, string notes = "说明") =>
        new(Version.Parse(version), "v" + version, notes, "https://example.com", null);

    [Fact]
    public async Task 有更高版本时为可更新_记下检查时间()
    {
        _source.Release = Release("0.6.0");

        var check = await Create().CheckAsync();

        Assert.Equal(AppUpdateState.Available, check.State);
        Assert.Equal(new Version(0, 6, 0), check.Release!.Version);
        Assert.False(Create().ShouldAutoCheck());
    }

    [Fact]
    public async Task 版本相同或更低时为最新()
    {
        _source.Release = Release("0.5.0");
        Assert.Equal(AppUpdateState.UpToDate, (await Create().CheckAsync()).State);

        _source.Release = Release("0.4.1");
        Assert.Equal(AppUpdateState.UpToDate, (await Create().CheckAsync()).State);
    }

    [Fact]
    public async Task 读不到时为失败_不记检查时间()
    {
        var service = Create();

        var check = await service.CheckAsync();

        Assert.Equal(AppUpdateState.Failed, check.State);
        Assert.Same(check, service.Last);
        Assert.True(service.ShouldAutoCheck());
    }

    [Fact]
    public async Task 自动检查_24小时一次_可以关闭()
    {
        _source.Release = Release("0.5.0");
        var service = Create();
        Assert.True(service.ShouldAutoCheck());

        await service.CheckAsync();
        _time.Now = Now.AddHours(23);
        Assert.False(service.ShouldAutoCheck());

        _time.Now = Now.AddHours(24);
        Assert.True(service.ShouldAutoCheck());

        service.AutoCheck = false;
        Assert.False(service.ShouldAutoCheck());
        Assert.False(Create().AutoCheck);
    }

    [Fact]
    public async Task 忽略的版本不弹_更新的版本照常弹()
    {
        _source.Release = Release("0.6.0");
        var service = Create();
        var check = await service.CheckAsync();
        Assert.True(service.ShouldPrompt(check));

        service.Ignore(check.Release!.Version);
        Assert.False(service.ShouldPrompt(check));
        Assert.False(Create().ShouldPrompt(check));

        _source.Release = Release("0.6.1");
        Assert.True(service.ShouldPrompt(await service.CheckAsync()));
    }

    [Fact]
    public async Task 最新或失败时不弹()
    {
        var service = Create();
        Assert.False(service.ShouldPrompt(await service.CheckAsync()));

        _source.Release = Release("0.5.0");
        Assert.False(service.ShouldPrompt(await service.CheckAsync()));
    }

    [Fact]
    public async Task 手动检查_1分钟内要等()
    {
        _source.Release = Release("0.5.0");
        var service = Create();
        Assert.Equal(TimeSpan.Zero, service.ManualWait());

        await service.CheckAsync();
        _time.Now = Now.AddSeconds(20);
        Assert.Equal(TimeSpan.FromSeconds(40), service.ManualWait());

        _time.Now = Now.AddMinutes(1);
        Assert.Equal(TimeSpan.Zero, service.ManualWait());
    }

    [Fact]
    public void 更新说明_新版本启动时取出一次()
    {
        Create("0.5.0").SaveNotes(Release("0.6.0", "- 新增自更新"));

        // 更新失败还在旧版本：不弹，也不清除
        Assert.Null(Create("0.5.0").TakeNotes());

        var notes = Create("0.6.0").TakeNotes()!;
        Assert.Equal(new Version(0, 6, 0), notes.Version);
        Assert.Equal("- 新增自更新", notes.Notes);
        Assert.Null(Create("0.6.0").TakeNotes());
    }

    [Fact]
    public void 过期的更新说明直接清除()
    {
        Create("0.5.0").SaveNotes(Release("0.6.0"));

        Assert.Null(Create("0.7.0").TakeNotes());
        Assert.Equal("", _settings.Get(SettingKeys.AppUpdateNotes));
    }

    private sealed class FakeSource : IAppReleaseSource
    {
        public AppRelease? Release { get; set; }

        public Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken = default) => Task.FromResult(Release);
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
