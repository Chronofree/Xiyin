using System.Text.Json;
using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class OfficialRecordsTests : IDisposable
{
    // 实测的官方记录
    private const string Config = """{"appId":"10003","version":"","state":"","bundles":{"UHD":{"version":"3.7.1","state":"","resourcePacks":["common","uhd"]}}}""";

    private static readonly DateTimeOffset Now = new(2026, 11, 21, 17, 0, 0, TimeSpan.FromHours(8));

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _game;
    private readonly string _backup;

    private readonly ResourceFile[] _files =
    [
        new("Wuthering Waves.exe", "bb", 20, []),
        new("Client/a.pak", "aa", 10, [new FileChunk(0, 9, "cc")]),
    ];

    public OfficialRecordsTests()
    {
        _game = Path.Combine(_root, "game");
        _backup = Path.Combine(_root, "backup");
        Directory.CreateDirectory(Path.Combine(_game, OfficialRecords.PackFolderName));
        File.WriteAllText(Path.Combine(_game, OfficialRecords.ConfigFileName), Config);
        File.WriteAllText(Path.Combine(_game, OfficialRecords.PackFolderName, "common.json"), """{"packName":"common","version":"3.7.1"}""");
        File.WriteAllText(Path.Combine(_game, OfficialRecords.LocalResourcesFileName), """{"resource":[]}""");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Read(params string[] parts) => File.ReadAllText(Path.Combine([_game, .. parts]));

    private void Write() => OfficialRecords.Write(_game, "UHD", "3.8.0", ["common", "uhd"], _files, _backup, Now);

    [Fact]
    public void 只改当前包体的版本_其他字段原样()
    {
        Write();

        Assert.Equal(
            """{"appId":"10003","version":"","state":"","bundles":{"UHD":{"version":"3.8.0","state":"","resourcePacks":["common","uhd"]}}}""",
            Read(OfficialRecords.ConfigFileName));
    }

    [Fact]
    public void 写每个资源包的版本()
    {
        Write();

        Assert.Equal("""{"packName":"common","version":"3.8.0"}""", Read(OfficialRecords.PackFolderName, "common.json"));
        Assert.Equal("""{"packName":"uhd","version":"3.8.0"}""", Read(OfficialRecords.PackFolderName, "uhd.json"));
    }

    [Fact]
    public void 本机文件清单_按路径排序_不带分块()
    {
        Write();

        using var document = JsonDocument.Parse(Read(OfficialRecords.LocalResourcesFileName));
        var list = document.RootElement.GetProperty("resource");
        Assert.Equal(2, list.GetArrayLength());
        Assert.Equal("Client/a.pak", list[0].GetProperty("dest").GetString());
        Assert.Equal(10, list[0].GetProperty("size").GetInt64());
        Assert.Equal("aa", list[0].GetProperty("md5").GetString());
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("chunkInfos").ValueKind);
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("fromFolder").ValueKind);
    }

    [Fact]
    public void 多个包体_都改成新版本_共用的资源包只写一份()
    {
        File.WriteAllText(
            Path.Combine(_game, OfficialRecords.ConfigFileName),
            """{"appId":"10003","version":"","state":"","bundles":{"UHD":{"version":"3.7.1","state":"","resourcePacks":["common","uhd"]},"HD":{"version":"3.7.1","state":"","resourcePacks":["common","hd"]}}}""");

        OfficialRecords.Write(
            _game,
            new Dictionary<string, IReadOnlyList<string>> { ["UHD"] = ["common", "uhd"], ["HD"] = ["common", "hd"] },
            "3.8.0",
            _files,
            _backup,
            Now);

        Assert.Equal(
            """{"appId":"10003","version":"","state":"","bundles":{"UHD":{"version":"3.8.0","state":"","resourcePacks":["common","uhd"]},"HD":{"version":"3.8.0","state":"","resourcePacks":["common","hd"]}}}""",
            Read(OfficialRecords.ConfigFileName));
        Assert.Equal(
            new[] { "common.json", "hd.json", "uhd.json" },
            Directory.GetFiles(Path.Combine(_game, OfficialRecords.PackFolderName)).Select(f => Path.GetFileName(f)).Order());
    }

    [Fact]
    public void 写之前备份原文件()
    {
        Write();

        var folder = Path.Combine(_backup, "20261121-170000");
        Assert.Equal(Config, File.ReadAllText(Path.Combine(folder, OfficialRecords.ConfigFileName)));
        Assert.True(File.Exists(Path.Combine(folder, OfficialRecords.PackFolderName, "common.json")));
        Assert.True(File.Exists(Path.Combine(folder, OfficialRecords.LocalResourcesFileName)));
    }

    [Fact]
    public void 备份只保留最近3份()
    {
        for (var i = 0; i < 5; i++)
        {
            OfficialRecords.Backup(_game, _backup, Now.AddMinutes(i));
        }

        Assert.Equal(
            new[] { "20261121-170200", "20261121-170300", "20261121-170400" },
            Directory.GetDirectories(_backup).Select(d => Path.GetFileName(d)).Order());
    }

    [Fact]
    public void 没有记录文件时_新建()
    {
        File.Delete(Path.Combine(_game, OfficialRecords.ConfigFileName));

        Write();

        Assert.Equal(
            """{"appId":"10003","version":"","state":"","bundles":{"UHD":{"version":"3.8.0","state":"","resourcePacks":["common","uhd"]}}}""",
            Read(OfficialRecords.ConfigFileName));
    }

    [Fact]
    public void 记录里没有这个包体时_加上()
    {
        var json = OfficialRecords.UpdateConfig(Config, "HD", "3.8.0", ["common", "hd"]);

        using var document = JsonDocument.Parse(json);
        var bundles = document.RootElement.GetProperty("bundles");
        Assert.Equal("3.7.1", bundles.GetProperty("UHD").GetProperty("version").GetString());
        Assert.Equal("3.8.0", bundles.GetProperty("HD").GetProperty("version").GetString());
    }

    [Fact]
    public void 去掉一个包体_其他字段原样_内容不对时不动()
    {
        var both = OfficialRecords.UpdateConfig(Config, "HD", "3.7.1", ["common", "hd"]);

        Assert.Equal(Config, OfficialRecords.RemoveFromConfig(both, "hd"));
        Assert.Equal("{坏的", OfficialRecords.RemoveFromConfig("{坏的", "HD"));
    }

    [Fact]
    public void 不留下临时文件()
    {
        Write();

        Assert.Empty(Directory.EnumerateFiles(_game, "*.xytmp", SearchOption.AllDirectories));
    }
}
