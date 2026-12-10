namespace Xiyin.Core.Community;

// 后台进程用：启动和睡眠醒来时调用 CatchUpAsync，之后每分钟调用 TickAsync
public sealed class SignCoordinator
{
    private readonly ICommunitySignService _service;
    private readonly ISignSettings _settings;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan> _jitter;
    private readonly ITowerService? _towers;
    private readonly IBriefingService? _briefings;

    private DateTimeOffset? _planned;
    private bool _running;

    public SignCoordinator(
        ICommunitySignService service,
        ISignSettings settings,
        TimeProvider time,
        Func<TimeSpan>? jitter = null,
        ITowerService? towers = null,
        IBriefingService? briefings = null)
    {
        _service = service;
        _settings = settings;
        _time = time;
        _jitter = jitter ?? (() => SignSchedule.RandomJitter(Random.Shared));
        _towers = towers;
        _briefings = briefings;
    }

    public DateTimeOffset? Planned => _planned;

    public Task CatchUpAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        if (SignSchedule.NextRun(now, _settings.GetLastDoneDay(), TimeSpan.Zero) <= now)
        {
            return RunAsync(sign: true, cancellationToken);
        }

        _planned = SignSchedule.NextRun(now, _settings.GetLastDoneDay(), _jitter());

        // 今天已签完，深塔和简报可能还没读
        return RunAsync(sign: false, cancellationToken);
    }

    public Task TickAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        _planned ??= SignSchedule.NextRun(now, _settings.GetLastDoneDay(), _jitter());
        return now >= _planned ? RunAsync(sign: true, cancellationToken) : Task.CompletedTask;
    }

    private async Task RunAsync(bool sign, CancellationToken cancellationToken)
    {
        if (_running || (!sign && _towers is null && _briefings is null))
        {
            return;
        }

        _running = true;
        try
        {
            if (sign && _settings.GetAutoSign())
            {
                Record(await _service.RunAsync(cancellationToken));
            }

            // 签到之后为每个角色读一次深塔和简报，一天一次
            if (_towers is not null)
            {
                await _towers.RunDailyAsync(cancellationToken);
            }

            if (_briefings is not null)
            {
                await _briefings.RunDailyAsync(cancellationToken);
            }
        }
        finally
        {
            if (sign)
            {
                var now = _time.GetUtcNow();
                _planned = SignSchedule.NextRun(now, SignSchedule.ServerDay(now), _jitter());
            }

            _running = false;
        }
    }

    private void Record(IReadOnlyList<RoleSignResult> results)
    {
        var now = _time.GetUtcNow();
        if (results.All(r => r.Outcome != RoleSignOutcome.Failed))
        {
            _settings.SetLastDoneDay(SignSchedule.ServerDay(now));
        }

        var failures = results
            .Where(r => r.Outcome is RoleSignOutcome.Failed or RoleSignOutcome.LoginExpired)
            .Select(r => new SignFailure(r.Account.RoleName, r.Outcome == RoleSignOutcome.LoginExpired, r.Message))
            .ToList();
        if (failures.Count > 0)
        {
            _settings.SetReport(new SignReport(now, failures, Seen: false));
        }
    }
}
