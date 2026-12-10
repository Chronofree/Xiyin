using Microsoft.Data.Sqlite;
using Xiyin.Core.PlayTime;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeStoreTests : IDisposable
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.FromUnixTimeSeconds(1_794_800_000);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqlitePlayTimeStore _store;

    public PlayTimeStoreTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqlitePlayTimeStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 保存后能读回()
    {
        var session = new PlaySession(100, T0, T0.AddMinutes(30), true, false, true);

        _store.Save(session);

        Assert.Equal(session, Assert.Single(_store.GetAll()));
    }

    [Fact]
    public void 同一次游玩再次保存_更新结束时间_不新增()
    {
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(1), true, false, false));
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(5), true, false, true));

        var saved = Assert.Single(_store.GetAll());
        Assert.Equal(T0.AddMinutes(5), saved.EndedAt);
        Assert.True(saved.Finished);
    }

    [Fact]
    public void 结束时间不会倒退()
    {
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(10), false, false, false));
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(5), false, false, false));

        Assert.Equal(T0.AddMinutes(10), Assert.Single(_store.GetAll()).EndedAt);
    }

    [Fact]
    public void 汐音重开后再次保存_保留原来的标记()
    {
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(1), true, false, false));
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(2), false, true, false));

        var saved = Assert.Single(_store.GetAll());
        Assert.True(saved.LaunchedByXiyin);
        Assert.False(saved.FoundAtStartup);
    }

    [Fact]
    public void 开始时间不同_是两次游玩_按开始时间排序()
    {
        _store.Save(new PlaySession(100, T0.AddHours(2), T0.AddHours(3), false, false, true));
        _store.Save(new PlaySession(100, T0, T0.AddHours(1), false, false, true));

        var all = _store.GetAll();
        Assert.Equal(2, all.Count);
        Assert.Equal(T0, all[0].StartedAt);
    }
}