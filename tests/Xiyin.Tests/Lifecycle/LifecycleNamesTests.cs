using Xiyin.Core.Lifecycle;

namespace Xiyin.Tests.Lifecycle;

public sealed class LifecycleNamesTests
{
    [Fact]
    public void 同一目录_大小写和末尾斜杠不同_名字相同()
    {
        var a = new LifecycleNames(@"D:\Games\Xiyin\data");
        var b = new LifecycleNames(@"d:\games\xiyin\DATA\");

        Assert.Equal(a.Exit, b.Exit);
    }

    [Fact]
    public void 不同目录_名字不同()
    {
        var a = new LifecycleNames(@"D:\Games\Xiyin\data");
        var b = new LifecycleNames(@"E:\Xiyin\data");

        Assert.NotEqual(a.Exit, b.Exit);
    }

    [Fact]
    public void 四个名字互不相同_都在当前会话范围内()
    {
        var names = new LifecycleNames(@"D:\Games\Xiyin\data");
        string[] all = [names.Background, names.Exit, names.LaunchBegan, names.Collapsed];

        Assert.Equal(4, all.Distinct().Count());
        Assert.All(all, name => Assert.StartsWith(@"Local\Xiyin.", name));
    }
}