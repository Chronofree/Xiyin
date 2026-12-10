using Microsoft.Data.Sqlite;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.Storage;

public sealed class SqliteSettingStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_dir, "data.db");

    public SqliteSettingStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private SqliteSettingStore CreateStore() => new(new XiyinDatabase(DbPath));

    [Fact]
    public void Get_不存在的键_返回null()
    {
        var store = CreateStore();
        Assert.Null(store.Get("not-exist"));
    }

    [Fact]
    public void Set后Get_返回写入的值()
    {
        var store = CreateStore();
        store.Set("game.path", @"D:\Wuthering Waves");
        Assert.Equal(@"D:\Wuthering Waves", store.Get("game.path"));
    }

    [Fact]
    public void 同一个键Set两次_后写的覆盖先写的()
    {
        var store = CreateStore();
        store.Set("launch.dx", "11");
        store.Set("launch.dx", "12");
        Assert.Equal("12", store.Get("launch.dx"));
    }

    [Fact]
    public void 重新打开数据库_设置仍然在()
    {
        CreateStore().Set("theme", "dark");
        var reopened = CreateStore();
        Assert.Equal("dark", reopened.Get("theme"));
    }
}