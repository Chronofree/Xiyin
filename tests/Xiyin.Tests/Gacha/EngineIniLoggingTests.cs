using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class EngineIniLoggingTests
{
    private const string Disabled =
        "[/Script/Engine.RendererSettings]\r\nr.Foo=1\r\n\r\n[Core.Log]\r\nGlobal=off\r\nLogTemp=Log\r\n\r\n[Audio]\r\nVolume=1\r\n";

    [Fact]
    public void 没有CoreLog段_日志开着()
    {
        Assert.False(EngineIniLogging.IsDisabled("[Audio]\r\nVolume=1\r\n"));
    }

    [Theory]
    [InlineData("Global=off")]
    [InlineData("Global=None")]
    [InlineData("  global = OFF  ")]
    public void CoreLog段里关闭_日志关着(string line)
    {
        Assert.True(EngineIniLogging.IsDisabled("[Core.Log]\r\n" + line + "\r\n"));
    }

    [Fact]
    public void Global是其他值_日志开着()
    {
        Assert.False(EngineIniLogging.IsDisabled("[Core.Log]\r\nGlobal=Log\r\n"));
    }

    [Fact]
    public void 其他段里的Global_不算()
    {
        Assert.False(EngineIniLogging.IsDisabled("[Audio]\r\nGlobal=off\r\n"));
    }

    [Fact]
    public void 段名大小写和空格不同_也认()
    {
        Assert.True(EngineIniLogging.IsDisabled(" [ core.log ] \nGlobal=off\n"));
    }

    [Fact]
    public void 打开日志_只删掉那一行_其余内容和CRLF不变()
    {
        const string expected =
            "[/Script/Engine.RendererSettings]\r\nr.Foo=1\r\n\r\n[Core.Log]\r\nLogTemp=Log\r\n\r\n[Audio]\r\nVolume=1\r\n";

        var enabled = EngineIniLogging.Enable(Disabled);

        Assert.Equal(expected, enabled);
        Assert.False(EngineIniLogging.IsDisabled(enabled));
    }

    [Fact]
    public void 本来就开着_原样返回()
    {
        const string text = "[Core.Log]\nGlobal=Log\n[Audio]\nGlobal=off";

        Assert.Equal(text, EngineIniLogging.Enable(text));
    }

    [Fact]
    public void 最后一行是关闭且没有换行_删掉()
    {
        Assert.Equal("[Core.Log]", EngineIniLogging.Enable("[Core.Log]\nGlobal=off"));
    }
}