using Xiyin.Core.Community;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class SignCoordinatorTests
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);
    private static readonly TimeSpan Jitter = TimeSpan.FromMinutes(10);

    private readonly ManualTimeProvider _time = new(At(20, 10, 0));
    private readonly SignSettings _settings = new(new InMemorySettingStore());
    private readonly FakeSignService _service = new();
    private readonly SignCoordinator _coordinator;

    public SignCoordinatorTests() => _coordinator = new SignCoordinator(_service, _settings, _time, () => Jitter);

    private static DateTimeOffset At(int day, int hour, int minute) => new(2026, 11, day, hour, minute, 0, Cn);

    private static RoleSignResult Result(RoleSignOutcome outcome, string role = "a") =>
        new(new CommunityAccount(1, "u", "r", role, true, true, false, At(1, 0, 0)), outcome, outcome.ToString());

    [Fact]
    public async Task 启动时今天还没签完_立即签_记今天完成()
    {
        _service.Next = [Result(RoleSignOutcome.Signed)];

        await _coordinator.CatchUpAsync();

        Assert.Equal(1, _service.Runs);
        Assert.Equal(new DateOnly(2026, 11, 20), _settings.GetLastDoneDay());
        Assert.Equal(At(21, 0, 15), _coordinator.Planned);
        Assert.Null(_settings.GetReport());
    }

    [Fact]
    public async Task 启动时今天已签完_不签_计划明天()
    {
        _settings.SetLastDoneDay(new DateOnly(2026, 11, 20));

        await _coordinator.CatchUpAsync();

        Assert.Equal(0, _service.Runs);
        Assert.Equal(At(21, 0, 15), _coordinator.Planned);
    }

    [Fact]
    public async Task 零点零二启动_等到计划时间才签()
    {
        _settings.SetLastDoneDay(new DateOnly(2026, 11, 19));
        _time.Now = At(20, 0, 2);

        await _coordinator.CatchUpAsync();
        _time.Now = At(20, 0, 14);
        await _coordinator.TickAsync();

        Assert.Equal(0, _service.Runs);

        _time.Now = At(20, 0, 15);
        await _coordinator.TickAsync();

        Assert.Equal(1, _service.Runs);
    }

    [Fact]
    public async Task 每分钟检查_同一天只签一次()
    {
        await _coordinator.CatchUpAsync();
        _time.Now = At(20, 10, 1);
        await _coordinator.TickAsync();
        _time.Now = At(20, 23, 59);
        await _coordinator.TickAsync();

        Assert.Equal(1, _service.Runs);

        _time.Now = At(21, 0, 15);
        await _coordinator.TickAsync();

        Assert.Equal(2, _service.Runs);
    }

    [Fact]
    public async Task 有失败_不记今天完成_写报告_下次计划明天()
    {
        _settings.SetLastDoneDay(new DateOnly(2026, 11, 19));
        _service.Next = [Result(RoleSignOutcome.Signed, "甲"), Result(RoleSignOutcome.Failed, "乙")];

        await _coordinator.CatchUpAsync();

        Assert.Equal(new DateOnly(2026, 11, 19), _settings.GetLastDoneDay());
        var report = _settings.GetReport()!;
        Assert.False(report.Seen);
        var failure = Assert.Single(report.Failures);
        Assert.Equal("乙", failure.RoleName);
        Assert.False(failure.LoginExpired);
        Assert.Equal(At(21, 0, 15), _coordinator.Planned);
    }

    [Fact]
    public async Task 登录失效_仍记今天完成_报告标为失效()
    {
        _service.Next = [Result(RoleSignOutcome.LoginExpired, "甲")];

        await _coordinator.CatchUpAsync();

        Assert.Equal(new DateOnly(2026, 11, 20), _settings.GetLastDoneDay());
        Assert.True(Assert.Single(_settings.GetReport()!.Failures).LoginExpired);
    }

    [Fact]
    public async Task 关闭自动签到_不签_计划明天()
    {
        _settings.SetAutoSign(false);

        await _coordinator.CatchUpAsync();

        Assert.Equal(0, _service.Runs);
        Assert.Equal(At(21, 0, 15), _coordinator.Planned);
    }

    [Fact]
    public async Task 签到出异常_计划仍推到明天_不会每分钟重试()
    {
        _service.Throw = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _coordinator.CatchUpAsync());

        Assert.Equal(At(21, 0, 15), _coordinator.Planned);
        _time.Now = At(20, 10, 1);
        _service.Throw = false;
        await _coordinator.TickAsync();
        Assert.Equal(1, _service.Runs);
    }

    [Fact]
    public async Task 签完之后读深塔()
    {
        var towers = new FakeTowerService(_service);
        var coordinator = new SignCoordinator(_service, _settings, _time, () => Jitter, towers);
        _service.Next = [Result(RoleSignOutcome.Signed)];

        await coordinator.CatchUpAsync();

        Assert.Equal(1, _service.Runs);
        Assert.Equal(1, towers.Runs);
        Assert.Equal(1, towers.SignRunsBefore);
    }

    [Fact]
    public async Task 今天已签完_启动时仍检查深塔()
    {
        var towers = new FakeTowerService(_service);
        var coordinator = new SignCoordinator(_service, _settings, _time, () => Jitter, towers);
        _settings.SetLastDoneDay(new DateOnly(2026, 11, 20));

        await coordinator.CatchUpAsync();

        Assert.Equal(0, _service.Runs);
        Assert.Equal(1, towers.Runs);
        Assert.Equal(At(21, 0, 15), coordinator.Planned);
    }

    [Fact]
    public async Task 关闭自动签到_仍读深塔()
    {
        var towers = new FakeTowerService(_service);
        var coordinator = new SignCoordinator(_service, _settings, _time, () => Jitter, towers);
        _settings.SetAutoSign(false);

        await coordinator.CatchUpAsync();

        Assert.Equal(0, _service.Runs);
        Assert.Equal(1, towers.Runs);
    }

    [Fact]
    public async Task 每分钟检查_没到签到时间不读深塔()
    {
        var towers = new FakeTowerService(_service);
        var coordinator = new SignCoordinator(_service, _settings, _time, () => Jitter, towers);
        _settings.SetLastDoneDay(new DateOnly(2026, 11, 20));

        await coordinator.TickAsync();

        Assert.Equal(0, towers.Runs);
    }

    [Fact]
    public async Task 签到出异常_不读深塔()
    {
        var towers = new FakeTowerService(_service);
        var coordinator = new SignCoordinator(_service, _settings, _time, () => Jitter, towers);
        _service.Throw = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.CatchUpAsync());

        Assert.Equal(0, towers.Runs);
    }

    [Fact]
    public async Task 签完之后读深塔_再读简报()
    {
        var order = new List<string>();
        var towers = new FakeTowerService(_service, () => order.Add("towers"));
        var briefings = new FakeBriefingService(() => order.Add("briefings"));
        var coordinator = new SignCoordinator(_service, _settings, _time, () => Jitter, towers, briefings);

        await coordinator.CatchUpAsync();

        Assert.Equal(1, _service.Runs);
        Assert.Equal(new[] { "towers", "briefings" }, order);
    }

    [Fact]
    public async Task 只有简报_今天已签完_启动时仍检查简报()
    {
        var briefings = new FakeBriefingService();
        var coordinator = new SignCoordinator(_service, _settings, _time, () => Jitter, briefings: briefings);
        _settings.SetLastDoneDay(new DateOnly(2026, 11, 20));

        await coordinator.CatchUpAsync();

        Assert.Equal(0, _service.Runs);
        Assert.Equal(1, briefings.Runs);
    }

    private sealed class FakeBriefingService(Action? onRun = null) : IBriefingService
    {
        public int Runs { get; private set; }

        public Task<bool> RunDailyAsync(CancellationToken cancellationToken = default)
        {
            Runs++;
            onRun?.Invoke();
            return Task.FromResult(true);
        }

        public IReadOnlyList<BriefingRecord> GetRecords(CommunityAccount account, BriefingKind kind) =>
            throw new NotSupportedException();

        public bool NeedsRefresh(CommunityAccount account, DateTimeOffset now) =>
            throw new NotSupportedException();

        public Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeTowerService(FakeSignService sign, Action? onRun = null) : ITowerService
    {
        public int Runs { get; private set; }

        // 读深塔时签到已经跑了几次
        public int SignRunsBefore { get; private set; }

        public Task<bool> RunDailyAsync(CancellationToken cancellationToken = default)
        {
            Runs++;
            SignRunsBefore = sign.Runs;
            onRun?.Invoke();
            return Task.FromResult(true);
        }

        public IReadOnlyList<TowerPeriod> GetPeriods(CommunityAccount account, TowerKind kind) =>
            throw new NotSupportedException();

        public TowerRecord? Get(CommunityAccount account, TowerKind kind, DateTimeOffset endAt) =>
            throw new NotSupportedException();

        public bool NeedsRefresh(CommunityAccount account, DateTimeOffset now) =>
            throw new NotSupportedException();

        public Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeSignService : ICommunitySignService
    {
        public IReadOnlyList<RoleSignResult> Next { get; set; } = [];

        public bool Throw { get; set; }

        public int Runs { get; private set; }

        public Task<IReadOnlyList<RoleSignResult>> RunAsync(CancellationToken cancellationToken = default)
        {
            Runs++;
            if (Throw)
            {
                throw new InvalidOperationException("测试");
            }

            return Task.FromResult(Next);
        }

        public Task<CommunityResult<SignStatus>> GetStatusAsync(CommunityAccount account, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RoleSignResult> SignOneAsync(CommunityAccount account, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
