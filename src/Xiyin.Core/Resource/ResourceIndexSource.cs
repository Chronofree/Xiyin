using Xiyin.Core.Wallpaper;

namespace Xiyin.Core.Resource;

public interface IResourceIndexSource
{
    // 连不上或内容不对时返回 null
    Task<LauncherIndex?> GetAsync(CancellationToken cancellationToken = default);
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

    public async Task<LauncherIndex?> GetAsync(CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(AttemptTimeout);

            try
            {
                var bytes = await _http.GetByteArrayAsync(ResourceEndpoints.IndexUrl, timeout.Token);
                return LauncherIndexParser.Parse(OfficialWallpaperParser.DecodeText(bytes));
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested
                                      && e is HttpRequestException or OperationCanceledException or InvalidDataException)
            {
                if (attempt >= MaxAttempts)
                {
                    return null;
                }

                await _delay(RetryDelay, cancellationToken);
            }
        }
    }
}
