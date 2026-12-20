using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Xiyin.Core.Logging;

namespace Xiyin.Core.Resource;

public interface IResourceManifestSource
{
    // 读取资源包的文件清单；所有服务器都失败时抛出 ResourceTaskException
    Task<IReadOnlyList<ResourceFile>> GetFilesAsync(
        IReadOnlyList<string> cdns, string indexFile, string? md5, CancellationToken cancellationToken = default);

    // 读取补丁清单
    Task<PatchManifest> GetPatchAsync(
        IReadOnlyList<string> cdns, string indexFile, string? md5, CancellationToken cancellationToken = default);
}

public sealed class ResourceManifestSource(HttpClient http) : IResourceManifestSource
{
    public Task<IReadOnlyList<ResourceFile>> GetFilesAsync(
        IReadOnlyList<string> cdns, string indexFile, string? md5, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<ResourceFile>>(cdns, indexFile, md5, ResourceFileList.Parse, cancellationToken);

    public Task<PatchManifest> GetPatchAsync(
        IReadOnlyList<string> cdns, string indexFile, string? md5, CancellationToken cancellationToken = default) =>
        GetAsync<PatchManifest>(cdns, indexFile, md5, PatchManifestParser.Parse, cancellationToken);

    // 按服务器顺序读取，核对 MD5 并解析，不对就换下一个
    private async Task<T> GetAsync<T>(
        IReadOnlyList<string> cdns, string indexFile, string? md5, Func<string, T?> parse, CancellationToken cancellationToken)
        where T : class
    {
        var error = ResourceError.Network;
        foreach (var cdn in cdns)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                var bytes = Decompress(await http.GetByteArrayAsync(ResourceUrls.Build(cdn, "", indexFile), cancellationToken));
                if (md5 is not null && !Convert.ToHexStringLower(MD5.HashData(bytes)).Equals(md5, StringComparison.OrdinalIgnoreCase))
                {
                    error = ResourceError.VerifyFailed;
                    continue;
                }

                if (parse(Encoding.UTF8.GetString(bytes).TrimStart('﻿')) is { } result)
                {
                    return result;
                }

                error = ResourceError.VerifyFailed;
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested
                                      && e is HttpRequestException or OperationCanceledException or InvalidDataException)
            {
                // 换下一个服务器
                Log.Warning("资源", $"从 {new Uri(cdn).Host} 读取 {Path.GetFileName(indexFile)} 失败，用时 {watch.ElapsedMilliseconds} 毫秒：{e.GetType().Name} {e.Message}");
            }
        }

        throw new ResourceTaskException(error, indexFile);
    }

    // 开头是 0x1F 0x8B 时先解压
    private static byte[] Decompress(byte[] bytes)
    {
        if (bytes.Length < 2 || bytes[0] != 0x1F || bytes[1] != 0x8B)
        {
            return bytes;
        }

        using var input = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }
}
