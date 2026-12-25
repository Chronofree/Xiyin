using System.Globalization;
using System.Text.Json;
using Xiyin.Core.Common;

namespace Xiyin.Tests.Common;

public sealed class JsonReadTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void 没有这一项或类型不对_返回空()
    {
        var root = Parse("""{ "a": { } }""");

        foreach (var name in new[] { "a", "b" })
        {
            Assert.Null(root.ReadString(name));
            Assert.Null(root.ReadNonEmpty(name));
            Assert.Null(root.ReadStringOrNumber(name));
            Assert.Null(root.ReadInt(name));
            Assert.Null(root.ReadLong(name));
            Assert.Null(root.ReadLongOrText(name));
            Assert.Null(root.ReadDouble(name));
            Assert.Null(root.ReadBool(name));
            Assert.Empty(root.ReadObjects(name));
        }
    }

    [Fact]
    public void 空字符串_只有ReadString照样返回()
    {
        var root = Parse("""{ "a": "" }""");

        Assert.Equal("", root.ReadString("a"));
        Assert.Null(root.ReadNonEmpty("a"));
        Assert.Null(root.ReadStringOrNumber("a"));
    }

    [Fact]
    public void 数字当文字读_只有ReadStringOrNumber认()
    {
        var root = Parse("""{ "a": 12 }""");

        Assert.Null(root.ReadString("a"));
        Assert.Null(root.ReadNonEmpty("a"));
        Assert.Equal("12", root.ReadStringOrNumber("a"));
    }

    [Fact]
    public void 文字当数字读_只有宽松的读法认()
    {
        var root = Parse("""{ "a": "12" }""");

        Assert.Null(root.ReadInt("a"));
        Assert.Null(root.ReadLong("a"));
        Assert.Equal(12, root.ReadInt("a", NumberStyles.None));
        Assert.Equal(12, root.ReadLongOrText("a"));
    }

    [Fact]
    public void 正负号和空格由styles决定()
    {
        var root = Parse("""{ "sign": "-8", "space": " 8 " }""");

        Assert.Null(root.ReadInt("sign", NumberStyles.None));
        Assert.Equal(-8, root.ReadInt("sign", NumberStyles.AllowLeadingSign));
        Assert.Null(root.ReadInt("space", NumberStyles.AllowLeadingSign));
        Assert.Equal(8, root.ReadInt("space", NumberStyles.Integer));
    }

    [Fact]
    public void 真假值()
    {
        var root = Parse("""{ "yes": true, "no": false, "text": "true" }""");

        Assert.True(root.ReadBool("yes"));
        Assert.False(root.ReadBool("no"));
        Assert.Null(root.ReadBool("text"));
    }

    [Fact]
    public void 数组里只取对象()
    {
        var root = Parse("""{ "list": [ { "id": 1 }, 2, "x", { "id": 3 } ] }""");

        Assert.Equal(new int?[] { 1, 3 }, root.ReadObjects("list").Select(e => e.ReadInt("id")));
    }
}
