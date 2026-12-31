using Xiyin.Core.Game;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Game;

public sealed class GameInstallStoreTests
{
    private const string GameDir = @"E:\Wuthering Waves\Wuthering Waves Game";
    private const string OtherDir = @"D:\Games\Wuthering Waves Game";

    private static readonly ResourceBundle Uhd380 = new("UHD", "uhd", "3.8.0");
    private static readonly ResourceBundle Uhd390 = new("UHD", "uhd", "3.9.0");
    private static readonly ResourceBundle Hd380 = new("HD", "hd", "3.8.0");

    [Fact]
    public void 第一次使用_从官方配置导入并保存()
    {
        var settings = new InMemorySettingStore();
        var reader = new CountingBundleReader(Uhd380);

        var info = new GameInstallStore(new FakeGameLocator(GameDir), settings, reader).Get();

        Assert.NotNull(info);
        Assert.Equal(GameDir, info.Directory);
        Assert.Equal([Uhd380], info.Bundles);
        Assert.Equal(1, reader.ReadCount);
        Assert.NotNull(settings.Get(SettingKeys.GameInstallInfo));
    }

    [Fact]
    public void 已有记录_不再读官方配置()
    {
        var settings = new InMemorySettingStore();
        var locator = new FakeGameLocator(GameDir);
        new GameInstallStore(locator, settings, new CountingBundleReader(Uhd380)).Get();

        // 模拟重启：新的实例，官方配置已被官方启动器改成 3.9.0
        var reader = new CountingBundleReader(Uhd390);
        var store = new GameInstallStore(locator, settings, reader);
        var first = store.Get();
        var second = store.Get();

        Assert.Equal(0, reader.ReadCount);
        Assert.Equal([Uhd380], first!.Bundles);
        Assert.Equal([Uhd380], second!.Bundles);
    }

    [Fact]
    public void 游戏目录变了_重新导入()
    {
        var settings = new InMemorySettingStore();
        var locator = new FakeGameLocator(GameDir);
        var reader = new CountingBundleReader(Uhd380);
        var store = new GameInstallStore(locator, settings, reader);
        store.Get();

        locator.Directory = OtherDir;
        reader.Bundles = [Hd380];
        var info = store.Get();

        Assert.Equal(2, reader.ReadCount);
        Assert.Equal(OtherDir, info!.Directory);
        Assert.Equal([Hd380], info.Bundles);
    }

    [Fact]
    public void 目录只差大小写或末尾斜杠_算同一个目录()
    {
        var settings = new InMemorySettingStore();
        var locator = new FakeGameLocator(GameDir);
        var reader = new CountingBundleReader(Uhd380);
        var store = new GameInstallStore(locator, settings, reader);
        store.Get();

        locator.Directory = GameDir.ToUpperInvariant() + @"\";
        store.Get();

        Assert.Equal(1, reader.ReadCount);
    }

    [Fact]
    public void 官方配置没有包体_不保存_本次运行内不重复读取()
    {
        var settings = new InMemorySettingStore();
        var reader = new CountingBundleReader();
        var store = new GameInstallStore(new FakeGameLocator(GameDir), settings, reader);

        var first = store.Get();
        var second = store.Get();

        Assert.Empty(first!.Bundles);
        Assert.Empty(second!.Bundles);
        Assert.Equal(1, reader.ReadCount);
        Assert.Null(settings.Get(SettingKeys.GameInstallInfo));
    }

    [Fact]
    public void 找不到游戏目录_返回null_不读官方配置()
    {
        var reader = new CountingBundleReader(Uhd380);

        var info = new GameInstallStore(new FakeGameLocator(null), new InMemorySettingStore(), reader).Get();

        Assert.Null(info);
        Assert.Equal(0, reader.ReadCount);
    }

    [Fact]
    public void Reimport_有记录也重新读取并保存()
    {
        var settings = new InMemorySettingStore();
        var locator = new FakeGameLocator(GameDir);
        var reader = new CountingBundleReader(Uhd380);
        var store = new GameInstallStore(locator, settings, reader);
        store.Get();

        reader.Bundles = [Uhd390];
        var info = store.Reimport();

        Assert.Equal(2, reader.ReadCount);
        Assert.Equal([Uhd390], info!.Bundles);
        Assert.Equal([Uhd390], new GameInstallStore(locator, settings, new CountingBundleReader()).Get()!.Bundles);
    }

    [Fact]
    public void Reimport_读不到包体_保留原来的记录()
    {
        var settings = new InMemorySettingStore();
        var locator = new FakeGameLocator(GameDir);
        var reader = new CountingBundleReader(Uhd380);
        var store = new GameInstallStore(locator, settings, reader);
        store.Get();

        reader.Bundles = [];
        var info = store.Reimport();

        Assert.Empty(info!.Bundles);
        Assert.Equal([Uhd380], store.Get()!.Bundles);
    }

    [Fact]
    public void Sync_在别处更新过_换成新版本并保存()
    {
        var settings = new InMemorySettingStore();
        var locator = new FakeGameLocator(GameDir);
        var reader = new CountingBundleReader(Uhd380);
        var store = new GameInstallStore(locator, settings, reader);
        store.Get();

        reader.Bundles = [Uhd390];

        Assert.True(store.Sync());
        Assert.Equal([Uhd390], store.Get()!.Bundles);
        Assert.Equal([Uhd390], new GameInstallStore(locator, settings, new CountingBundleReader()).Get()!.Bundles);
        Assert.False(store.Sync());
    }

    [Fact]
    public void Sync_只是顺序不同_不算变化()
    {
        var reader = new CountingBundleReader(Uhd380, Hd380);
        var store = new GameInstallStore(new FakeGameLocator(GameDir), new InMemorySettingStore(), reader);
        store.Get();

        reader.Bundles = [Hd380, Uhd380];

        Assert.False(store.Sync());
    }

    [Fact]
    public void Sync_读不到包体或版本_保留原来的记录()
    {
        var reader = new CountingBundleReader(Uhd380);
        var store = new GameInstallStore(new FakeGameLocator(GameDir), new InMemorySettingStore(), reader);
        store.Get();

        reader.Bundles = [];
        Assert.False(store.Sync());

        reader.Bundles = [new ResourceBundle("UHD", "uhd")];
        Assert.False(store.Sync());
        Assert.Equal([Uhd380], store.Get()!.Bundles);
    }

    [Fact]
    public void Sync_文件被占用_不报错_保留原来的记录()
    {
        var settings = new InMemorySettingStore();
        var locator = new FakeGameLocator(GameDir);
        new GameInstallStore(locator, settings, new CountingBundleReader(Uhd380)).Get();
        var store = new GameInstallStore(locator, settings, new LockedBundleReader());

        Assert.False(store.Sync());
        Assert.Equal([Uhd380], store.Get()!.Bundles);
    }

    [Fact]
    public void Sync_找不到游戏目录_没有变化()
    {
        Assert.False(new GameInstallStore(new FakeGameLocator(null), new InMemorySettingStore(), new CountingBundleReader(Uhd380)).Sync());
    }

    private sealed class LockedBundleReader : IResourceBundleReader
    {
        public IReadOnlyList<ResourceBundle> Read(string gameDirectory) => throw new IOException("文件被占用");
    }

    [Fact]
    public void Json_写入后读回_内容不变()
    {
        var info = new GameInstallInfo(
            GameDir,
            [Uhd380, new ResourceBundle("XYZ", "xyz")],
            new DateTimeOffset(2026, 11, 15, 21, 30, 0, TimeSpan.FromHours(8)));

        var parsed = GameInstallInfoJson.Parse(GameInstallInfoJson.Write(info));

        Assert.NotNull(parsed);
        Assert.Equal(info.Directory, parsed.Directory);
        Assert.Equal(info.Bundles, parsed.Bundles);
        Assert.Equal(info.ImportedAt, parsed.ImportedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("不是 JSON")]
    [InlineData("""{"bundles":[]}""")]
    [InlineData("""{"directory":"E:\\Game"}""")]
    public void Json_内容不完整或格式错误_返回null(string? json)
    {
        Assert.Null(GameInstallInfoJson.Parse(json));
    }

    [Fact]
    public void VersionOf_取当前使用的包体的版本()
    {
        var info = new GameInstallInfo(GameDir, [new ResourceBundle("HD", "hd", "3.7.0"), Uhd380], DateTimeOffset.Now);

        Assert.Equal("3.8.0", info.VersionOf(null));
        Assert.Equal("3.7.0", info.VersionOf("HD"));
    }
}