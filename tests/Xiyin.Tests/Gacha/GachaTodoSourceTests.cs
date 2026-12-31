using Microsoft.Data.Sqlite;
using Xiyin.Core.Gacha;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaTodoSourceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteGachaRecordStore _store;
    private readonly InMemorySettingStore _settings = new();
    private readonly GachaTodoSource _source;

    public GachaTodoSourceTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqliteGachaRecordStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
        _source = new GachaTodoSource(_store, new GachaSettings(_settings), _settings);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 没有记录_不提醒()
    {
        Assert.Empty(_source.GetItems(Now));
        Assert.Null(_settings.Get(SettingKeys.GachaLastUpdate));
    }

    [Fact]
    public void 刚升级_从第一次看到开始算满30天()
    {
        AddRecords("100000001");

        Assert.Empty(_source.GetItems(Now));
        Assert.Empty(_source.GetItems(Now.AddDays(29.9)));

        var item = Assert.Single(_source.GetItems(Now.AddDays(32)));
        Assert.Equal("抽卡记录已 32 天没更新", item.Name);
        Assert.Null(item.EndAt);
        Assert.True(item is { IsSoon: true, CanRemind: true });
    }

    [Fact]
    public void 每30天换一个标识_标识里没有UID()
    {
        AddRecords("100000001");
        _settings.Set(SettingKeys.GachaLastUpdate, $"100000001:{Now.ToUnixTimeSeconds()}");

        var first = Key(30);

        Assert.Equal(first, Key(59));
        Assert.NotEqual(first, Key(60));
        Assert.DoesNotContain("100000001", first);

        string Key(int days) => Assert.Single(_source.GetItems(Now.AddDays(days))).Key;
    }

    [Fact]
    public void 只看选中的账号()
    {
        AddRecords("100000001");
        AddRecords("100000002");
        _settings.Set(
            SettingKeys.GachaLastUpdate,
            $"100000001:{Now.AddDays(-40).ToUnixTimeSeconds()},100000002:{Now.AddDays(-1).ToUnixTimeSeconds()}");

        _settings.Set(SettingKeys.GachaSelectedPlayer, "100000002");
        Assert.Empty(_source.GetItems(Now));

        _settings.Set(SettingKeys.GachaSelectedPlayer, "100000001");
        Assert.Single(_source.GetItems(Now));
    }

    private void AddRecords(string playerId) =>
        _store.Merge(GachaRecordIds.Assign(playerId, 1, [GachaSamples.Item("2026-11-12 11:16:30")]));
}
