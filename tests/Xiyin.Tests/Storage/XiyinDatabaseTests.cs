using Microsoft.Data.Sqlite;
using Xiyin.Core.Gacha;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.Storage;

public sealed class XiyinDatabaseTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public XiyinDatabaseTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 旧数据库没有来源列_升级后原有记录都是官方()
    {
        var path = Path.Combine(_root, "data.db");
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE gacha_record (
                    player_id TEXT NOT NULL,
                    id        TEXT NOT NULL,
                    pool_type INTEGER NOT NULL,
                    pulled_at INTEGER NOT NULL,
                    item_id   TEXT NOT NULL,
                    name      TEXT NOT NULL,
                    item_type TEXT NOT NULL,
                    rank      INTEGER NOT NULL,
                    count     INTEGER NOT NULL,
                    PRIMARY KEY (player_id, id)
                );
                INSERT INTO gacha_record VALUES ('100000001', '17944533900101', 1, 1794453390, '1503', '维里奈', '角色', 5, 1);
                """;
            command.ExecuteNonQuery();
        }

        // 第二次打开时列已经有了，不再改
        _ = new XiyinDatabase(path);
        var store = new SqliteGachaRecordStore(new XiyinDatabase(path));

        var record = Assert.Single(store.GetAll("100000001"));
        Assert.Equal("维里奈", record.Name);
        Assert.Equal(GachaRecordSource.Official, record.Source);
    }
}
