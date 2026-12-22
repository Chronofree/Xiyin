using System.Diagnostics;
using Xiyin.Core.Logging;
using Xiyin.Core.Wallpaper;

namespace Xiyin.Core.Resource;

public interface IResourceIndexSource
{
    // 连不上或内容不对时返回 null
    Task<LauncherIndex?> GetAsync(CancellationToken cancellationToken = default);

    // 本进程最近一次读到的清单；暂停后继续时清单服务器连不上，可以用它接着做
    LauncherIndex? Last { get; }
}

public sealed class ResourceIndexSource : IResourceIndexSource
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

    private readonly HttpClient _http;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public ResourceIndexSource(HttpClient http, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _http = http;
        _delay = delay ?? ((span, token) => Task.Delay(span, token));
    }

    public LauncherIndex? Last { get; private set; }

    public async Task<LauncherIndex?> GetAsync(CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(AttemptTimeout);
            var watch = Stopwatch.StartNew();

            try
            {
                var bytes = await _http.GetByteArrayAsync(ResourceEndpoints.IndexUrl, timeout.Token);
                var index = LauncherIndexParser.Parse(OfficialWallpaperParser.DecodeText(bytes));
                Last = index ?? Last;
                return index;
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested
                                      && e is HttpRequestException or OperationCanceledException or InvalidDataException)
            {
                Log.Warning("资源", $"读取清单第 {attempt} 次失败，用时 {watch.ElapsedMilliseconds} 毫秒：{e.GetType().Name} {e.Message}");
                if (attempt >= MaxAttempts)
                {
                    return null;
                }

                await _delay(RetryDelay, cancellationToken);
            }
        }
    }
}
