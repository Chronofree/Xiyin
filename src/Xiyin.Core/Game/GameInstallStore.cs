using System.Text;
using System.Text.Json;
using Xiyin.Core.Common;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Game;

public sealed record GameInstallInfo(string Directory, IReadOnlyList<ResourceBundle> Bundles, DateTimeOffset ImportedAt)
{
    public string? VersionOf(string? preferredBundle) =>
        ResourceBundles.ChooseDefault(Bundles, preferredBundle)?.Version;
}

public interface IGameInstallStore
{
    GameInstallInfo? Get();

    GameInstallInfo? Reimport();

    // 游戏目录里的官方版本记录和自己的不同时重新读取，返回有没有变化：
    // 用官方启动器或另一份汐音更新过游戏。读不到时保留原来的
    bool Sync();
}

public sealed class GameInstallStore(
    IGameLocator locator,
    ISettingStore settings,
    IResourceBundleReader reader) : IGameInstallStore
{
    private GameInstallInfo? _cached;

    public GameInstallInfo? Get()
    {
        var directory = locator.Locate();
        if (directory is null)
        {
            return null;
        }

        _cached ??= GameInstallInfoJson.Parse(settings.Get(SettingKeys.GameInstallInfo));
        if (_cached is not null && SameDirectory(_cached.Directory, directory))
        {
            return _cached;
        }

        return Import(directory);
    }

    public GameInstallInfo? Reimport()
    {
        var directory = locator.Locate();
        return directory is null ? null : Import(directory);
    }

    public bool Sync()
    {
        if (locator.Locate() is not { } directory)
        {
            return false;
        }

        try
        {
            IReadOnlyList<ResourceBundle> before = Get()?.Bundles ?? [];
            var now = reader.Read(directory);
            if (now.All(b => b.Version is null) || Ordered(now).SequenceEqual(Ordered(before)))
            {
                return false;
            }

            Save(directory, now);
            Log.Info("游戏", $"游戏已在别处更新，重新读取：{Describe(before)} → {Describe(now)}");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 官方启动器正在写
            Log.Warning("游戏", "读取官方版本记录失败，下次再试", e);
            return false;
        }
    }

    private static IEnumerable<ResourceBundle> Ordered(IEnumerable<ResourceBundle> bundles) =>
        bundles.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase);

    private static string Describe(IReadOnlyList<ResourceBundle> bundles) =>
        bundles.Count == 0 ? "无" : string.Join("、", Ordered(bundles).Select(b => $"{b.Name} {b.Version}".TrimEnd()));

    private GameInstallInfo Import(string directory) => Save(directory, reader.Read(directory));

    private GameInstallInfo Save(string directory, IReadOnlyList<ResourceBundle> bundles)
    {
        var info = new GameInstallInfo(directory, bundles, DateTimeOffset.Now);

        if (info.Bundles.Count > 0)
        {
            settings.Set(SettingKeys.GameInstallInfo, GameInstallInfoJson.Write(info));
            _cached = info;
        }
        else if (_cached is null || !SameDirectory(_cached.Directory, directory))
        {
            _cached = info;
        }

        return info;
    }

    private static bool SameDirectory(string a, string b) =>
        string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
}

/// <summary>安装信息与 JSON 文本互转。</summary>
public static class GameInstallInfoJson
{
    public static string Write(GameInstallInfo info)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("directory", info.Directory);
            writer.WriteString("importedAt", info.ImportedAt);
            writer.WriteStartArray("bundles");
            foreach (var bundle in info.Bundles)
            {
                writer.WriteStartObject();
                writer.WriteString("name", bundle.Name);
                writer.WriteString("launchValue", bundle.LaunchValue);
                if (bundle.Version is not null)
                {
                    writer.WriteString("version", bundle.Version);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static GameInstallInfo? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || root.ReadString("directory") is not { } directory
                || !root.TryGetProperty("bundles", out var array)
                || array.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var bundles = new List<ResourceBundle>();
            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object
                    && item.ReadString("name") is { } name
                    && item.ReadString("launchValue") is { } launchValue)
                {
                    bundles.Add(new ResourceBundle(name, launchValue, item.ReadString("version")));
                }
            }

            var importedAt = root.TryGetProperty("importedAt", out var time)
                             && time.ValueKind == JsonValueKind.String
                             && time.TryGetDateTimeOffset(out var parsed)
                ? parsed
                : DateTimeOffset.MinValue;

            return new GameInstallInfo(directory, bundles, importedAt);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}