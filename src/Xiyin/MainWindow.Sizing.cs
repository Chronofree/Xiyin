using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using WinRT.Interop;
using Xiyin.Core.Windowing;

namespace Xiyin;

// 主窗口：窗口尺寸、位置和最小尺寸
public sealed partial class MainWindow
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    private double WindowScale() => GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;

    private void ApplyInitialSize()
    {
        var scale = WindowScale();
        var workArea = WorkArea();

        UpdateMinimumSize(scale);

        var saved = _windowSettings.GetPlacement();
        RectInt32 rect;
        if (saved is not null && WindowLayout.Restore(saved, Displays(), Frame(scale)) is { } restored)
        {
            rect = new RectInt32(restored.X, restored.Y, restored.Width, restored.Height);
            _maximizeOnShow = saved.Maximized;
            Debug.WriteLine($"[汐音·窗口] 恢复位置 {restored}，最大化 {saved.Maximized}");
        }
        else
        {
            var (width, height) = WindowLayout.DefaultSize(scale, Frame(scale), workArea);
            var (x, y) = WindowLayout.CenterIn(width, height, workArea);
            rect = new RectInt32(x, y, width, height);
        }

        AppWindow.MoveAndResize(rect);

        if (WindowScale() != scale)
        {
            AppWindow.MoveAndResize(rect);
            UpdateMinimumSize(WindowScale());
        }

        RecordNormalBounds();
    }

    private static List<DisplayInfo> Displays()
    {
        var result = new List<DisplayInfo>();
        var areas = DisplayArea.FindAll();
        for (var i = 0; i < areas.Count; i++)
        {
            var area = areas[i];
            var work = area.WorkArea;
            var monitor = Microsoft.UI.Win32Interop.GetMonitorFromDisplayId(area.DisplayId);
            var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1.0;
            result.Add(new DisplayInfo(new PixelRect(work.X, work.Y, work.Width, work.Height), scale));
        }

        return result;
    }

    private void RecordNormalBounds()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            return;
        }

        switch (presenter.State)
        {
            case OverlappedPresenterState.Restored:
                _normalBounds = new PixelRect(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
                _normalScale = WindowScale();
                _lastMaximized = false;
                break;
            case OverlappedPresenterState.Maximized:
                _lastMaximized = true;
                break;
        }
    }

    public void ApplySavedState()
    {
        if (_maximizeOnShow && AppWindow.Presenter is OverlappedPresenter presenter)
        {
            _maximizeOnShow = false;
            presenter.Maximize();
        }
    }

    public void SavePlacement()
    {
        if (_normalBounds is not { } bounds)
        {
            return;
        }

        try
        {
            _windowSettings.SetPlacement(new WindowPlacement(bounds, _normalScale, _lastMaximized));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[汐音·窗口] 保存位置失败：{ex.Message}");
        }
    }

    private void UpdateMinimumSize(double scale)
    {
        if (scale == _minimumSizeScale || AppWindow.Presenter is not OverlappedPresenter presenter)
        {
            return;
        }

        _minimumSizeScale = scale;
        var (width, height) = WindowLayout.MinimumSize(scale, Frame(scale), WorkArea());
        presenter.PreferredMinimumWidth = width;
        presenter.PreferredMinimumHeight = height;
    }

    private WindowFrame Frame(double scale)
    {
        var caption = AppWindow.TitleBar.Height > 0
            ? AppWindow.TitleBar.Height
            : WindowLayout.ToPixels(WindowLayout.CaptionHeight, scale);
        return new WindowFrame(
            AppWindow.Size.Width - AppWindow.ClientSize.Width,
            AppWindow.Size.Height - AppWindow.ClientSize.Height,
            caption);
    }

    private PixelRect WorkArea()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        return new PixelRect(area.X, area.Y, area.Width, area.Height);
    }
}
