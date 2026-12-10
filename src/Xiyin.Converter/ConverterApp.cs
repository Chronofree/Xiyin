using System.Text;
using Xiyin.Core.Gacha;

namespace Xiyin.Converter;

public static class ConverterApp
{
    public const string Usage = "用法：Xiyin.Converter <原项目的 data 目录> [输出目录]";
    public const string AppName = "Xiyin.Converter";

    public static int Run(string[] args, TextWriter output, DateTimeOffset now)
    {
        if (args.Length is < 1 or > 2)
        {
            output.WriteLine(Usage);
            return 2;
        }

        var dataDirectory = args[0];
        var outputDirectory = args.Length > 1 ? args[1] : Directory.GetCurrentDirectory();

        if (!Directory.Exists(dataDirectory))
        {
            output.WriteLine($"找不到目录：{dataDirectory}");
            return 1;
        }

        var playerDirectories = Directory.GetDirectories(dataDirectory)
            .Where(d => File.Exists(Path.Combine(d, "pool.json")))
            .OrderBy(d => d, StringComparer.Ordinal)
            .ToList();

        if (playerDirectories.Count == 0)
        {
            output.WriteLine($"{dataDirectory} 下面没有找到 <玩家ID>\\pool.json");
            return 1;
        }

        var catalog = GachaCatalogProvider.LoadBuiltIn();
        var version = GachaTransfer.EntryVersion();
        var files = new List<(string Path, byte[] Bytes)>();

        foreach (var directory in playerDirectories)
        {
            var playerId = Path.GetFileName(directory);
            output.WriteLine($"玩家 {playerId}");

            try
            {
                var json = File.ReadAllText(Path.Combine(directory, "pool.json"), Encoding.UTF8);
                var conversion = LegacyPoolFile.Convert(playerId, json, catalog);
                var bytes = GachaExchange.Write(new GachaExchangePlayer(playerId, conversion.Records), now, version, AppName);
                Verify(conversion, bytes, output);

                files.Add((Path.Combine(outputDirectory, FileName(playerId, now)), bytes));
                output.WriteLine($"  共 {conversion.Records.Count} 条");
            }
            catch (Exception e) when (e is LegacyFormatException or IOException or UnauthorizedAccessException)
            {
                output.WriteLine($"  出错：{e.Message}");
                output.WriteLine("已停止，没有写入任何文件。");
                return 1;
            }
        }

        try
        {
            Directory.CreateDirectory(outputDirectory);
            foreach (var (path, bytes) in files)
            {
                File.WriteAllBytes(path, bytes);
                output.WriteLine($"已写入 {path}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"写入失败：{e.Message}");
            return 1;
        }

        output.WriteLine("完成。在汐音的抽卡页选择“⋯ → 导入…”，选中上面的文件。");
        return 0;
    }

    public static string FileName(string playerId, DateTimeOffset now) =>
        $"Xiyin-抽卡记录-{playerId}-原项目-{now:yyyyMMdd}.json";

    private static void Verify(LegacyConversion conversion, byte[] bytes, TextWriter output)
    {
        var parsed = GachaExchange.Parse(Encoding.UTF8.GetString(bytes));
        if (!parsed.Succeeded)
        {
            throw new LegacyFormatException($"写出的内容无法读回（{parsed.Error}，第 {parsed.RecordIndex} 条：{parsed.Detail}）");
        }

        var written = parsed.Players.Single().Records
            .GroupBy(r => r.PoolType)
            .ToDictionary(g => g.Key, g => g.Count());

        foreach (var pool in conversion.Pools)
        {
            var after = written.GetValueOrDefault(pool.PoolType);
            output.WriteLine($"  {pool.PoolType:D2} {pool.PoolName}：{pool.Count} → {after}");
            if (after != pool.Count)
            {
                throw new LegacyFormatException($"「{pool.PoolName}」转换前 {pool.Count} 条，转换后 {after} 条");
            }
        }
    }
}