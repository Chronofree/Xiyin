using Xiyin.Core.Windowing;

namespace Xiyin.Tests.Windowing;

public sealed class WindowLayoutTests
{
    private static readonly PixelRect Big = new(0, 0, 3840, 2088);
    private static readonly PixelRect Fhd = new(0, 0, 1920, 1032);

    private static readonly WindowFrame FrameWithoutCaption = new(24, 60, 48);

    private static readonly WindowFrame FrameWithCaption = new(24, 12, 48);

    [Fact]
    public void ClientSize不含标题栏_内容区要加上标题栏()
    {
        Assert.Equal(48, FrameWithoutCaption.ContentExtraHeight);
        Assert.Equal(0, FrameWithCaption.ContentExtraHeight);
    }

    [Fact]
    public void 默认尺寸_150缩放_内容区1920乘1080加上边框()
    {
        Assert.Equal((1944, 1092), WindowLayout.DefaultSize(1.5, FrameWithoutCaption, Big));
        Assert.Equal((1944, 1092), WindowLayout.DefaultSize(1.5, FrameWithCaption, Big));
    }

    [Fact]
    public void 默认尺寸_100缩放_无边框时就是1280乘720()
    {
        Assert.Equal((1280, 720), WindowLayout.DefaultSize(1.0, new WindowFrame(0, 0, 32), Big));
    }

    [Fact]
    public void 默认尺寸_放不下_按16比9缩到工作区以内()
    {
        Assert.Equal((1837, 1032), WindowLayout.DefaultSize(1.5, FrameWithoutCaption, Fhd));
    }

    [Fact]
    public void 最小尺寸_150缩放_内容区1650乘928加上边框()
    {
        Assert.Equal((1674, 940), WindowLayout.MinimumSize(1.5, FrameWithoutCaption, Big));
    }

    [Fact]
    public void 最小尺寸_不超过工作区()
    {
        Assert.Equal((1837, 1032), WindowLayout.MinimumSize(2.0, FrameWithoutCaption, Fhd));
    }

    [Fact]
    public void 窗口大小_包含最小和默认_从小到大()
    {
        var widths = WindowLayout.SizePresets.Select(p => p.Width).ToList();

        Assert.Equal(WindowLayout.MinWidth, widths[0]);
        Assert.Contains(WindowLayout.DefaultWidth, widths);
        Assert.Equal(widths.Order(), widths);
    }

    [Theory]
    [InlineData(1.0, 4)] // 1920 宽加上边框和任务栏放不下
    [InlineData(1.5, 1)]
    [InlineData(2.0, 1)]
    public void 窗口大小_只列出屏幕放得下的_最小的总在(double scale, int count)
    {
        Assert.Equal(count, WindowLayout.PresetsFor(scale, FrameWithoutCaption, Fhd).Count);
    }

    [Theory]
    [InlineData(1280, 720, 1)]
    [InlineData(1100, 620, 0)]
    [InlineData(1281, 720, 1)]
    [InlineData(1350, 759, -1)]
    [InlineData(1280, 1000, -1)]
    public void 窗口大小_对应当前窗口(int width, int height, int expected)
    {
        Assert.Equal(expected, WindowLayout.IndexOfPreset(WindowLayout.SizePresets, width, height));
    }

    [Fact]
    public void 窗口大小_选项写宽高和说明()
    {
        string[] expected = ["1100 × 619（最小）", "1280 × 720（默认）", "1440 × 810", "1600 × 900", "1920 × 1080"];

        Assert.Equal(expected, WindowLayout.SizePresets.Select(p => p.Text).ToArray());
    }

    [Fact]
    public void 换窗口大小_中心不动_超出屏幕时往里挪()
    {
        var frame = new WindowFrame(0, 0, 32);
        var large = WindowLayout.SizePresets.First(p => p.Width == 1600);

        Assert.Equal(new PixelRect(160, 90, 1600, 900), WindowLayout.Resize(large, new PixelRect(320, 180, 1280, 720), 1.0, frame, Fhd));
        Assert.Equal(new PixelRect(0, 0, 1600, 900), WindowLayout.Resize(large, new PixelRect(0, 0, 1280, 720), 1.0, frame, Fhd));
    }

    [Fact]
    public void 居中_在工作区中间()
    {
        Assert.Equal((320, 156), WindowLayout.CenterIn(1280, 720, Fhd));
    }

    [Fact]
    public void 居中_工作区不在原点_加上偏移()
    {
        var second = new PixelRect(1920, 40, 1920, 1032);

        Assert.Equal((2240, 196), WindowLayout.CenterIn(1280, 720, second));
    }

    [Fact]
    public void 居中_窗口比工作区大_贴左上角()
    {
        Assert.Equal((0, 0), WindowLayout.CenterIn(2000, 1100, Fhd));
    }

    [Fact]
    public void 放在主窗口中间()
    {
        var owner = new PixelRect(300, 100, 1280, 720);

        Assert.Equal(new PixelRect(720, 110, 440, 700), WindowLayout.CenterOver(440, 700, owner, Fhd));
    }

    [Fact]
    public void 放在主窗口中间_主窗口在副屏()
    {
        var second = new PixelRect(1920, 40, 1920, 1032);
        var owner = new PixelRect(2000, 140, 1280, 720);

        Assert.Equal(new PixelRect(2420, 150, 440, 700), WindowLayout.CenterOver(440, 700, owner, second));
    }

    [Fact]
    public void 放在主窗口中间_主窗口有一部分在屏幕外_留在工作区里()
    {
        var owner = new PixelRect(-1000, -400, 1280, 720);

        Assert.Equal(new PixelRect(0, 0, 440, 700), WindowLayout.CenterOver(440, 700, owner, Fhd));
    }

    [Fact]
    public void 放在主窗口中间_比工作区高_缩到工作区高度()
    {
        var owner = new PixelRect(300, 100, 1280, 720);

        var rect = WindowLayout.CenterOver(440, 2000, owner, Fhd);

        Assert.Equal(0, rect.Y);
        Assert.Equal(Fhd.Height, rect.Height);
    }

    [Theory]
    [InlineData(1100, 1.25, 1375)]
    [InlineData(620, 1.75, 1085)]
    public void 换算_四舍五入(int effective, double scale, int expected)
    {
        Assert.Equal(expected, WindowLayout.ToPixels(effective, scale));
    }

    private static readonly WindowFrame NoFrame = new(0, 0, 32);
    private static readonly DisplayInfo Main = new(Fhd, 1.0);
    private static readonly DisplayInfo Right = new(new PixelRect(1920, 0, 2560, 1392), 1.0);

    private static WindowPlacement Saved(int x, int y, int width, int height, double scale = 1.0) =>
        new(new PixelRect(x, y, width, height), scale, false);

    [Fact]
    public void 恢复_同一块显示器_原样恢复()
    {
        Assert.Equal(new PixelRect(100, 80, 1600, 900), WindowLayout.Restore(Saved(100, 80, 1600, 900), [Main], NoFrame));
    }

    [Fact]
    public void 恢复_以前保存的不是16比9_按宽度改成16比9()
    {
        Assert.Equal(new PixelRect(100, 80, 1400, 788), WindowLayout.Restore(Saved(100, 80, 1400, 800), [Main], NoFrame));
    }

    [Fact]
    public void 恢复_在第二块显示器上_恢复到第二块()
    {
        Assert.Equal(new PixelRect(2200, 100, 1600, 900), WindowLayout.Restore(Saved(2200, 100, 1600, 900), [Main, Right], NoFrame));
    }

    [Fact]
    public void 恢复_原来的显示器不在了_返回空()
    {
        Assert.Null(WindowLayout.Restore(Saved(2200, 100, 1600, 900), [Main], NoFrame));
    }

    [Fact]
    public void 恢复_中心不在任何显示器上但有重叠_放到重叠的那块并推回工作区()
    {
        Assert.Equal(new PixelRect(640, 100, 1280, 720), WindowLayout.Restore(Saved(1500, 100, 1280, 720), [Main], NoFrame));
    }

    [Fact]
    public void 恢复_缩放从100变成150_大小按比例换算_左上角不变()
    {
        var big = new DisplayInfo(Big, 1.5);

        Assert.Equal(new PixelRect(100, 80, 1920, 1080), WindowLayout.Restore(Saved(100, 80, 1280, 720), [big], NoFrame));
    }

    [Fact]
    public void 恢复_比工作区大_缩到工作区大小()
    {
        Assert.Equal(new PixelRect(0, 0, 1834, 1032), WindowLayout.Restore(Saved(0, 0, 3000, 1500), [Main], NoFrame));
    }

    [Fact]
    public void 恢复_比最小尺寸小_放大到最小尺寸()
    {
        Assert.Equal(new PixelRect(100, 100, 1100, 619), WindowLayout.Restore(Saved(100, 100, 800, 500), [Main], NoFrame));
    }

    [Fact]
    public void 恢复_跑出工作区左上角_推回来()
    {
        Assert.Equal(new PixelRect(0, 0, 1280, 720), WindowLayout.Restore(Saved(-300, -50, 1280, 720), [Main], NoFrame));
    }

    // ===== 拖动改大小时保持 16:9 =====

    [Theory]
    [InlineData(SizingEdge.Right)]
    [InlineData(SizingEdge.Left)]
    [InlineData(SizingEdge.BottomRight)]
    [InlineData(SizingEdge.BottomLeft)]
    public void 拖左右边或下方的角_按宽度算高度_上边不动(SizingEdge edge)
    {
        Assert.Equal(new PixelRect(100, 100, 1600, 900), WindowLayout.KeepRatio(new PixelRect(100, 100, 1600, 700), edge, NoFrame));
    }

    [Theory]
    [InlineData(SizingEdge.TopLeft)]
    [InlineData(SizingEdge.TopRight)]
    public void 拖上方的角_按宽度算高度_下边不动(SizingEdge edge)
    {
        Assert.Equal(new PixelRect(100, -100, 1600, 900), WindowLayout.KeepRatio(new PixelRect(100, 100, 1600, 700), edge, NoFrame));
    }

    [Theory]
    [InlineData(SizingEdge.Top)]
    [InlineData(SizingEdge.Bottom)]
    public void 拖上下边_按高度算宽度_左边不动(SizingEdge edge)
    {
        Assert.Equal(new PixelRect(100, 100, 1600, 900), WindowLayout.KeepRatio(new PixelRect(100, 100, 1300, 900), edge, NoFrame));
    }

    [Fact]
    public void 有边框时_按内容区算16比9()
    {
        // 内容区 1600 宽 → 900 高，窗口再加上边框
        Assert.Equal(new PixelRect(0, 0, 1624, 912), WindowLayout.KeepRatio(new PixelRect(0, 0, 1624, 960), SizingEdge.Right, FrameWithoutCaption));
    }

    [Fact]
    public void 按高度算宽度时向下取整_高度不会超出()
    {
        Assert.Equal(1100, WindowLayout.ContentWidthFor(619));
        Assert.Equal(619, WindowLayout.ContentHeightFor(1100));
    }
}