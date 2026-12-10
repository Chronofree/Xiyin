using System.Text;
using Xiyin.Converter;
using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Converter;

public sealed class ConverterAppTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 12, 0, 0, TimeSpan.FromHours(8));

    private const string Valid = """
        {"角色活动唤取":[
          {"resourceId":1512,"qualityLevel":5,"resourceType":"角色","name":"莉莉","count":1,"time":"2026-11-12 11:16:30"},
          {"resourceId":21010043,"qualityLevel":3,"resourceType":"武器","name":"远行者长刃·辟路","count":1,"time":"2026-11-12 11:16:22"}
        ],"武器活动唤取":[]}
        """;

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly StringWriter _output = new();

    public ConverterAppTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string DataDirectory => Path.Combine(_root, "data");

    private string OutputDirectory => Path.Combine(_root, "out");

    [Fact]
    public void 转换成功_写出能导入的文件_条数一致()
    {
        WritePool("100000001", Valid);

        var code = ConverterApp.Run([DataDirectory, OutputDirectory], _output, Now);

        Assert.Equal(0, code);
        var path = Path.Combine(OutputDirectory, "Xiyin-抽卡记录-100000001-原项目-20261117.json");
        var parsed = GachaExchange.Parse(File.ReadAllText(path, Encoding.UTF8));
        Assert.True(parsed.Succeeded);
        Assert.Equal(2, Assert.Single(parsed.Players).Records.Count);
        Assert.Contains("01 角色活动唤取：2 → 2", _output.ToString());
        Assert.Contains("\"export_app\": \"Xiyin.Converter\"", File.ReadAllText(path, Encoding.UTF8));
    }

    [Fact]
    public void 不修改原文件()
    {
        var pool = WritePool("100000001", Valid);
        var before = File.ReadAllBytes(pool);
        var modified = File.GetLastWriteTimeUtc(pool);

        ConverterApp.Run([DataDirectory, OutputDirectory], _output, Now);

        Assert.Equal(before, File.ReadAllBytes(pool));
        Assert.Equal(modified, File.GetLastWriteTimeUtc(pool));
    }

    [Fact]
    public void 有一个玩家出错_停止_一个文件都不写()
    {
        WritePool("100000001", Valid);
        WritePool("200000002", """{"不认识的卡池":[]}""");

        var code = ConverterApp.Run([DataDirectory, OutputDirectory], _output, Now);

        Assert.Equal(1, code);
        Assert.False(Directory.Exists(OutputDirectory) && Directory.EnumerateFiles(OutputDirectory).Any());
        Assert.Contains("不认识的卡池名称", _output.ToString());
    }

    [Fact]
    public void 参数不对_打印用法()
    {
        Assert.Equal(2, ConverterApp.Run([], _output, Now));
        Assert.Contains(ConverterApp.Usage, _output.ToString());
    }

    [Fact]
    public void 目录里没有玩家数据()
    {
        Directory.CreateDirectory(DataDirectory);

        Assert.Equal(1, ConverterApp.Run([DataDirectory, OutputDirectory], _output, Now));
    }

    private string WritePool(string playerId, string json)
    {
        var directory = Path.Combine(DataDirectory, playerId);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "pool.json");
        File.WriteAllText(path, json, new UTF8Encoding(false));
        return path;
    }
}