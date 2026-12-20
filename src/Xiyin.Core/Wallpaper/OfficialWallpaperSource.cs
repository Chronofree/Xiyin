using System.Text.Json;
using System.IO.Compression;
using System.Text;
using Xiyin.Core.Logging;
using Xiyin.Core.Resource;

namespace Xiyin.Core.Wallpaper;

public interface IOfficialWallpaperSource
{
    /// <summary>获取官方当期壁纸</summary>
    Task<OfficialWallpaper?> GetCurrentAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// 官方当期壁纸：
/// 1. 取 index.json，读 config.functionCode.background 得到背景配置编号；
/// 2. 取 background/{编号}/zh-Hans.json，读视频地址和第一帧图片地址
/// </summary>
public sealed class OfficialWallpaperSource(HttpClient http) : IOfficialWallpaperSource
{
    public const string BaseUrl = ResourceEndpoints.LauncherBaseUrl;

    // 网络时好时坏，每次最多等 8 秒，失败了重试，最多 3 次
    private const int MaxAttempts = 3;
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(8);

    public async Task<OfficialWallpaper?> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var index = await GetTextAsync($"{BaseUrl}/index.json", cancellationToken);
            var key = OfficialWallpaperParser.ParseBackgroundKey(index);
            if (key is null)
            {
                return null;
            }

            var background = await GetTextAsync($"{BaseUrl}/background/{key}/zh-Hans.json", cancellationToken);
            return OfficialWallpaperParser.ParseBackground(key, background);
        }
        catch (HttpRequestException e)
        {
            return Failed(e); // 断网、404 等
        }
        catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed(e); // 请求超时
        }
        catch (InvalidDataException e)
        {
            return Failed(e); // 开头像 gzip，但解压失败（数据损坏）
        }
    }

    private static OfficialWallpaper? Failed(Exception e)
    {
        Log.Warning("壁纸", $"读取官方壁纸配置失败：{e.GetType().Name} {e.Message}");
        return null;
    }

    // 官方 CDN 返回的 JSON 是 gzip 压缩过的（开头两个字节是 0x1F 0x8B），要先解压
    private async Task<string> GetTextAsync(string url, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            // 这一次请求单独计时，8 秒没完成就放弃这一次
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(AttemptTimeout);

            try
            {
                var bytes = await http.GetByteArrayAsync(url, timeout.Token);
                return OfficialWallpaperParser.DecodeText(bytes);
            }
            catch (Exception e) when (attempt < MaxAttempts
                                      && !cancellationToken.IsCancellationRequested
                                      && (e is HttpRequestException or OperationCanceledException))
            {
                // 还有重试机会，而且不是调用方主动取消：歇半秒再试
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            }
        }
    }
}

/// <summary>解析官方返回的 JSON</summary>
public static class OfficialWallpaperParser
{
    /// <summary>
    /// 把返回的字节转成文字：开头是 0x1F 0x8B（gzip 的标志）就先解压
    /// 用 StreamReader 读，顺便去掉文件开头可能有的 UTF-8 标记（BOM），否则 JSON 解析会出错
    /// </summary>
    public static string DecodeText(byte[] bytes)
    {
        Stream stream = new MemoryStream(bytes);
        if (bytes.Length >= 2 && bytes[0] == 0x1F && bytes[1] == 0x8B)
        {
            stream = new GZipStream(stream, CompressionMode.Decompress);
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static string? ParseBackgroundKey(string indexJson)
    {
        try
        {
            using var document = JsonDocument.Parse(indexJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("config", out var config)
                && config.ValueKind == JsonValueKind.Object
                && config.TryGetProperty("functionCode", out var functionCode)
                && functionCode.ValueKind == JsonValueKind.Object
                && functionCode.TryGetProperty("background", out var background)
                && background.ValueKind == JsonValueKind.String)
            {
                var key = background.GetString();
                return string.IsNullOrWhiteSpace(key) ? null : key;
            }
        }
        catch (JsonException)
        {
            // 格式不对
        }

        return null;
    }

    /// <summary>
    /// 从背景配置读出地址，实测返回：
    /// functionSwitch=1 表示启用；backgroundFileType=2 表示 backgroundFile 是视频；
    /// firstFrameImage 是视频第一帧的图片；slogan 是宣传标语图
    /// </summary>
    public static OfficialWallpaper? ParseBackground(string key, string backgroundJson)
    {
        try
        {
            using var document = JsonDocument.Parse(backgroundJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (root.TryGetProperty("functionSwitch", out var functionSwitch)
                && functionSwitch.ValueKind == JsonValueKind.Number
                && functionSwitch.GetInt32() != 1)
            {
                return null;
            }

            var file = GetHttpsUrl(root, "backgroundFile");
            var fileType = root.TryGetProperty("backgroundFileType", out var type) && type.ValueKind == JsonValueKind.Number
                ? type.GetInt32()
                : 0;
            var image = GetHttpsUrl(root, "firstFrameImage");

            var video = fileType == 2 ? file : null;
            image ??= fileType == 2 ? null : file;

            return video is null && image is null ? null : new OfficialWallpaper(key, video, image, GetHttpsUrl(root, "slogan"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // 只接受 https 地址
    private static string? GetHttpsUrl(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            && Uri.TryCreate(value.GetString(), UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps)
        {
            return value.GetString();
        }

        return null;
    }
}