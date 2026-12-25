using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Xiyin.Core.Resource;

// 官方启动器的版本记录：只在更新全部成功后写，写法与官方启动器更新完相同
public static class OfficialRecords
{
    public const string ConfigFileName = "launcherDownloadConfig.json";
    public const string PackFolderName = "launcherDownloadConfig";
    public const string LocalResourcesFileName = "LocalGameResources.json";
    public const int KeepBackups = 3;

    private const string BackupTimeFormat = "yyyyMMdd-HHmmss";

    public static void Write(
        string gameDirectory,
        string bundle,
        string version,
        IReadOnlyList<string> packNames,
        IReadOnlyList<ResourceFile> files,
        string backupRoot,
        DateTimeOffset now) =>
        Write(
            gameDirectory,
            new Dictionary<string, IReadOnlyList<string>> { [bundle] = packNames },
            version,
            files,
            backupRoot,
            now);

    // bundles：包体 → 它的资源包名；每个包体都改成新版本，共用的资源包只写一次
    public static void Write(
        string gameDirectory,
        IReadOnlyDictionary<string, IReadOnlyList<string>> bundles,
        string version,
        IReadOnlyList<ResourceFile> files,
        string backupRoot,
        DateTimeOffset now)
    {
        Backup(gameDirectory, backupRoot, now);

        var configPath = Path.Combine(gameDirectory, ConfigFileName);
        var config = ReadOrNull(configPath);
        foreach (var (bundle, packs) in bundles)
        {
            config = UpdateConfig(config, bundle, version, packs);
        }

        if (config is not null)
        {
            WriteAtomically(configPath, config);
        }

        var packFolder = Path.Combine(gameDirectory, PackFolderName);
        Directory.CreateDirectory(packFolder);
        foreach (var name in bundles.Values.SelectMany(p => p).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var pack = new JsonObject { ["packName"] = name, ["version"] = version };
            WriteAtomically(Path.Combine(packFolder, name + ".json"), pack.ToJsonString());
        }

        WriteAtomically(Path.Combine(gameDirectory, LocalResourcesFileName), LocalResources(files));
    }

    // 删除一个包体：去掉它和它独有的资源包的记录；files 是剩下的包体的文件
    // 最后才改 launcherDownloadConfig.json：前面出错时包体仍算已安装，可以再删一次
    public static void Remove(
        string gameDirectory,
        string bundle,
        IEnumerable<string> packNames,
        IReadOnlyList<ResourceFile> files,
        string backupRoot,
        DateTimeOffset now)
    {
        Backup(gameDirectory, backupRoot, now);
        WriteAtomically(Path.Combine(gameDirectory, LocalResourcesFileName), LocalResources(files));

        // 文件夹或文件可能本来就没有
        foreach (var record in packNames.Select(n => Path.Combine(gameDirectory, PackFolderName, n + ".json")).Where(File.Exists))
        {
            File.Delete(record);
        }

        var configPath = Path.Combine(gameDirectory, ConfigFileName);
        if (ReadOrNull(configPath) is { } config)
        {
            WriteAtomically(configPath, RemoveFromConfig(config, bundle));
        }
    }

    // 只去掉这个包体，其他字段原样保留；内容不对时原样返回
    public static string RemoveFromConfig(string json, string bundle)
    {
        if (TryParse(json) is not { } root || root["bundles"] is not JsonObject bundles)
        {
            return json;
        }

        foreach (var key in bundles.Select(b => b.Key).Where(k => k.Equals(bundle, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            bundles.Remove(key);
        }

        return root.ToJsonString();
    }

    // 只改当前包体的 version 和 state，其他字段原样保留
    public static string UpdateConfig(string? json, string bundle, string version, IReadOnlyList<string> packNames)
    {
        var root = (json is null ? null : TryParse(json)) ?? new JsonObject
        {
            ["appId"] = "10003",
            ["version"] = "",
            ["state"] = "",
        };

        if (root["bundles"] is not JsonObject bundles)
        {
            bundles = new JsonObject();
            root["bundles"] = bundles;
        }

        if (bundles[bundle] is not JsonObject entry)
        {
            entry = new JsonObject();
            bundles[bundle] = entry;
        }

        entry["version"] = version;
        entry["state"] = "";
        if (entry["resourcePacks"] is not JsonArray)
        {
            entry["resourcePacks"] = new JsonArray(packNames.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray());
        }

        return root.ToJsonString();
    }

    public static string LocalResources(IReadOnlyList<ResourceFile> files)
    {
        var list = new JsonArray();
        foreach (var file in files.OrderBy(f => f.Dest, StringComparer.Ordinal))
        {
            // 声明为 JsonNode，用不需要反射的 Add 重载，发布裁剪时不报警告
            JsonNode item = new JsonObject
            {
                ["dest"] = file.Dest,
                ["size"] = file.Size,
                ["md5"] = file.Md5,
                ["fromFolder"] = null,
                ["chunkInfos"] = null,
            };
            list.Add(item);
        }

        return new JsonObject { ["resource"] = list }.ToJsonString();
    }

    // 备份到 backupRoot\<时间>\，只保留最近几份
    public static void Backup(string gameDirectory, string backupRoot, DateTimeOffset now)
    {
        var target = Path.Combine(backupRoot, now.ToString(BackupTimeFormat, CultureInfo.InvariantCulture));
        var sources = new List<string>
        {
            Path.Combine(gameDirectory, ConfigFileName),
            Path.Combine(gameDirectory, LocalResourcesFileName),
        };
        var packFolder = Path.Combine(gameDirectory, PackFolderName);
        if (Directory.Exists(packFolder))
        {
            sources.AddRange(Directory.EnumerateFiles(packFolder, "*.json"));
        }

        foreach (var source in sources.Where(File.Exists))
        {
            var relative = Path.GetRelativePath(gameDirectory, source);
            var destination = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: true);
        }

        if (Directory.Exists(backupRoot))
        {
            foreach (var old in Directory.EnumerateDirectories(backupRoot)
                         .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
                         .Skip(KeepBackups))
            {
                Directory.Delete(old, recursive: true);
            }
        }
    }

    private static string? ReadOrNull(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    private static JsonObject? TryParse(string json)
    {
        try
        {
            return JsonNode.Parse(json.TrimStart('﻿')) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void WriteAtomically(string path, string content)
    {
        var temp = path + ".xytmp";
        File.WriteAllText(temp, content);
        File.Move(temp, path, overwrite: true);
    }
}
