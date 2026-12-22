using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class UpdateJournalTests : IDisposable
{
    private readonly string _staging = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_staging))
        {
            Directory.Delete(_staging, recursive: true);
        }
    }

    [Fact]
    public void 记下的步骤_重新读取后还在()
    {
        var journal = UpdateJournal.Load(_staging, "3.7.1");
        journal.MarkDone("common/group/a.krpdiff");

        var loaded = UpdateJournal.Load(_staging, "3.7.1");

        Assert.True(loaded.IsDone("common/group/a.krpdiff"));
        Assert.False(loaded.IsDone("common/files"));
    }

    [Fact]
    public void 起始版本不同_当作没有记录()
    {
        UpdateJournal.Load(_staging, "3.7.0").MarkDone("common/files");

        Assert.False(UpdateJournal.Load(_staging, "3.7.1").IsDone("common/files"));
    }

    [Fact]
    public void 只预下载过_不算已经替换()
    {
        var journal = UpdateJournal.Load(_staging, "3.8.0");
        journal.MarkDone("predownload/common");
        Assert.False(journal.HasReplaced);

        journal.MarkDone("common/group/a.krpdiff");
        Assert.True(journal.HasReplaced);
    }

    [Fact]
    public void 记下模式_重新读取后还在_不算已经替换()
    {
        var journal = UpdateJournal.Load(_staging, "3.8.0");
        Assert.Null(journal.Mode);

        journal.SetMode(ResourceMode.Minimal);
        journal.SetMode(ResourceMode.Full);
        journal.SetMode(ResourceMode.Minimal);

        var loaded = UpdateJournal.Load(_staging, "3.8.0");
        Assert.Equal(ResourceMode.Minimal, loaded.Mode);
        Assert.False(loaded.HasReplaced);
        Assert.False(loaded.HasPredownloaded);
    }

    [Fact]
    public void 内容损坏_当作没有记录()
    {
        Directory.CreateDirectory(_staging);
        File.WriteAllText(Path.Combine(_staging, UpdateJournal.FileName), "{坏掉的");

        Assert.False(UpdateJournal.Load(_staging, "3.7.1").HasReplaced);
    }

    [Fact]
    public void 核对和合成失败的记录_不算已经替换_校验值变了就对不上()
    {
        var journal = UpdateJournal.Load(_staging, "3.8.0");
        var file = new ResourceFile("a.krpdiff", "aaaa", 10, []);
        journal.MarkDone(UpdateJournal.VerifiedKey("common", file));
        journal.MarkDone(UpdateJournal.FallbackKey("common", "a.krpdiff"));

        Assert.False(journal.HasReplaced);
        Assert.True(journal.IsDone(UpdateJournal.VerifiedKey("common", file)));
        Assert.False(journal.IsDone(UpdateJournal.VerifiedKey("common", file with { Md5 = "bbbb" })));
    }

    [Fact]
    public void 一次记多个_重新读取后都在()
    {
        UpdateJournal.Load(_staging, "3.8.0").MarkDone(["common/files", "common/delete"]);

        var loaded = UpdateJournal.Load(_staging, "3.8.0");
        Assert.True(loaded.IsDone("common/files"));
        Assert.True(loaded.IsDone("common/delete"));
    }
}
