using Xiyin.Core.Lifecycle;

namespace Xiyin.Tests.Lifecycle;

public sealed class ProcessRoleTests
{
    [Fact]
    public void 没有参数_界面进程()
    {
        Assert.Equal(ProcessRole.Window, ProcessRoles.FromArguments([]));
    }

    [Theory]
    [InlineData("--background")]
    [InlineData("--BACKGROUND")]
    public void 带后台参数_后台进程(string argument)
    {
        Assert.Equal(ProcessRole.Background, ProcessRoles.FromArguments([argument]));
    }

    [Fact]
    public void 其他参数_界面进程()
    {
        Assert.Equal(ProcessRole.Window, ProcessRoles.FromArguments(["--hide", "background"]));
    }

    [Theory]
    [InlineData("--restore")]
    [InlineData("--RESTORE")]
    public void 带恢复参数_界面进程_是恢复(string argument)
    {
        Assert.Equal(ProcessRole.Window, ProcessRoles.FromArguments([argument]));
        Assert.True(ProcessRoles.IsRestore([@"D:\Xiyin\Xiyin.exe", argument]));
    }

    [Fact]
    public void 没有恢复参数_不是恢复()
    {
        Assert.False(ProcessRoles.IsRestore([]));
        Assert.False(ProcessRoles.IsRestore([@"D:\Xiyin\Xiyin.exe", "--background", "restore"]));
    }
}