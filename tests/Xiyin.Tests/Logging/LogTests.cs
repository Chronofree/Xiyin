using System.IO.Compression;
using Xiyin.Core.Logging;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Logging;

public sealed class LogTests : IDisposable
{
    private static readonly DateTimeOffset Day1 = new(2026, 12, 20, 9, 30, 0, TimeSpan.Zero);
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new(Day1);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string Read(DateTimeOffset day, string role = LogRoles.Ui) => File.ReadAllText(LogFiles.PathFor(_folder, role, day));

    private void Touch(string name, int bytes = 10)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(Path.Combine(_folder, name), new byte[bytes]);
    }

    [Fact]
    public void 写入一行_带时间级别和分类()
    {
        using (var log = new AppLog(_folder, LogRoles.Ui, _time))
        {
            log.Write(LogSeverity.Info, "资源", "预下载开始 4.0.0");
            Assert.True(log.Flush(Wait));
        }

        Assert.Equal("2026-12-20 09:30:00.000 [INFO] [资源] 预下载开始 4.0.0" + Environment.NewLine, Read(Day1));
    }

    [Fact]
    public void 按天分文件()
    {
        using var log = new AppLog(_folder, LogRoles.Background, _time);
        log.Write(LogSeverity.Info, "启动", "第一天");
        _time.Now = Day1.AddDays(1);
        log.Write(LogSeverity.Warning, "启动", "第二天");
        Assert.True(log.Flush(Wait));

        Assert.Contains("第一天", Read(Day1, LogRoles.Background));
        Assert.Contains("[WARN] [启动] 第二天", Read(Day1.AddDays(1), LogRoles.Background));
        Assert.Equal("background-20261221.log", Path.GetFileName(LogFiles.PathFor(_folder, LogRoles.Background, Day1.AddDays(1))));
    }

    [Fact]
    public void 超过大小上限_只再写一行提示()
    {
        using var log = new AppLog(_folder, LogRoles.Ui, _time, maxFileBytes: 300);
        for (var i = 0; i < 20; i++)
        {
            log.Write(LogSeverity.Info, "测试", $"第 {i} 行");
        }

        Assert.True(log.Flush(Wait));

        var text = Read(Day1);
        Assert.Single(text.Split(Environment.NewLine), line => line.Contains("已达到大小上限", StringComparison.Ordinal));
        Assert.DoesNotContain("第 19 行", text);
    }

    [Fact]
    public void 错误带异常和调用栈()
    {
        Exception error;
        try
        {
            throw new InvalidOperationException("出错了");
        }
        catch (InvalidOperationException e)
        {
            error = e;
        }

        using var log = new AppLog(_folder, LogRoles.Ui, _time);
        log.Write(LogSeverity.Error, "资源", "任务失败", error);
        Assert.True(log.Flush(Wait));

        var text = Read(Day1);
        Assert.Contains("[ERROR] [资源] 任务失败", text);
        Assert.Contains("System.InvalidOperationException: 出错了", text);
        Assert.Contains(nameof(错误带异常和调用栈), text);
    }

    [Theory]
    [InlineData("UID 100000001 已登录", "UID *** 已登录")]
    [InlineData("角色 1001234567", "角色 ***")]
    [InlineData("编号 12345678 · 大小 36326707686", "编号 12345678 · 大小 36326707686")]
    [InlineData("token=a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8", "token=***")]
    [InlineData("文件 0d9b609a48504946bd02577fa7f0a81f/uhd", "文件 ***/uhd")]
    [InlineData("Client_Content_Paks_pakchunk_WindowsNoEditor", "Client_Content_Paks_pakchunk_WindowsNoEditor")]
    [InlineData(@"C:\Users\Alice\AppData\Local\Xiyin", @"%USERPROFILE%\AppData\Local\Xiyin")]
    public void 遮掉敏感信息(string input, string expected)
    {
        Assert.Equal(expected, LogRedactor.Redact(input, @"C:\Users\alice"));
    }

    [Fact]
    public void 清理过期日志_保留最近14天_不动其他文件()
    {
        Touch("ui-20261206.log");
        Touch("ui-20261207.log");
        Touch("background-20261220.log");
        Touch("notes.txt");
        Touch("ui-latest.log");

        Assert.Equal(1, LogFiles.RemoveExpired(_folder, new DateOnly(2026, 12, 20)));

        Assert.Equal(
            new[] { "background-20261220.log", "notes.txt", "ui-20261207.log", "ui-latest.log" },
            Directory.GetFiles(_folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void 手动清理_保留今天的文件_统计占用()
    {
        Touch("ui-20261218.log", 100);
        Touch("background-20261219.log", 200);
        Touch("ui-20261220.log", 50);
        var today = new DateOnly(2026, 12, 20);

        Assert.Equal((3, 350L), LogFiles.Usage(_folder));
        Assert.Equal((2, 300L), LogFiles.Usage(_folder, today));

        Assert.Equal(2, LogFiles.Clear(_folder, today));
        Assert.Equal((1, 50L), LogFiles.Usage(_folder));
    }

    [Fact]
    public void 导出最近3天_打包成zip()
    {
        Touch("ui-20261217.log");
        Touch("ui-20261218.log");
        Touch("background-20261220.log");
        var zip = Path.Combine(_folder, "out", "logs.zip");

        Assert.Equal(2, LogFiles.Export(_folder, zip, new DateOnly(2026, 12, 20)));

        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(new[] { "background-20261220.log", "ui-20261218.log" }, archive.Entries.Select(e => e.Name));
    }

    [Fact]
    public void 没有日志_不生成导出文件()
    {
        var zip = Path.Combine(_folder, "logs.zip");

        Assert.Equal(0, LogFiles.Export(_folder, zip, new DateOnly(2026, 12, 20)));
        Assert.False(File.Exists(zip));
    }

    [Fact]
    public void 全局入口_启动时写一行启动信息_关闭时写完()
    {
        Log.Start(_folder, LogRoles.Update, "0.6.2", _time);
        Log.Info("更新", "开始替换文件");
        Log.Shutdown();
        Log.Info("更新", "关闭后不再写入");

        var text = Read(Day1, LogRoles.Update);
        Assert.Contains("[INFO] [启动] 汐音 0.6.2", text);
        Assert.Contains("开始替换文件", text);
        Assert.DoesNotContain("关闭后不再写入", text);
    }
}
