using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using WinRT.Interop;
using Xiyin.Core.Logging;
using Xiyin.Core.Windowing;

namespace Xiyin;

// 主窗口：窗口尺寸、位置和最小尺寸；拖动改大小时保持 16:9
public sealed partial class MainWindow
{
    private const uint WmSizing = 0x0214;
    private const uint WmEnterSizeMove = 0x0231;
    private static readonly UIntPtr SizingSubclassId = 1;

    private delegate IntPtr SubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, UIntPtr data);

    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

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
            Log.Warning("窗口", "保存窗口位置失败", ex);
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
        var width = AppWindow.Size.Width - AppWindow.ClientSize.Width;
        var height = AppWindow.Size.Height - AppWindow.ClientSize.Height;

        // 标题栏加高后，客户区少算的可能是标准高度，也可能是加高后的高度，取接近的
        var top = height - width / 2;
        var standard = WindowLayout.ToPixels(WindowLayout.CaptionHeight, scale);
        var tall = AppWindow.TitleBar.Height;
        var caption = tall > 0 && Math.Abs(top - tall) < Math.Abs(top - standard) ? tall : standard;
        return new WindowFrame(width, height, caption);
    }

    // ===== 设置里选窗口大小 =====

    public IReadOnlyList<WindowSizePreset> AvailableSizes()
    {
        var scale = WindowScale();
        return WindowLayout.PresetsFor(scale, Frame(scale), WorkArea());
    }

    // 内容区大小，按显示缩放换算
    public (int Width, int Height) CurrentSize()
    {
        var scale = WindowScale();
        var (width, height) = Frame(scale).ContentFor(AppWindow.Size.Width, AppWindow.Size.Height);
        return ((int)Math.Round(width / scale), (int)Math.Round(height / scale));
    }

    public void ApplySize(WindowSizePreset preset)
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized } presenter)
        {
            presenter.Restore();
        }

        var scale = WindowScale();
        var current = new PixelRect(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        var rect = WindowLayout.Resize(preset, current, scale, Frame(scale), WorkArea());
        AppWindow.MoveAndResize(new RectInt32(rect.X, rect.Y, rect.Width, rect.Height));
    }

    // ===== 拖动改大小时保持 16:9 =====

    // 委托要一直留着，否则会被回收
    private SubclassProc? _sizingProc;
    private WindowFrame? _sizingFrame;

    private void HookSizing()
    {
        _sizingProc = OnWindowMessage;
        SetWindowSubclass(WindowNative.GetWindowHandle(this), _sizingProc, SizingSubclassId, UIntPtr.Zero);
    }

    private void UnhookSizing()
    {
        if (_sizingProc is not null)
        {
            RemoveWindowSubclass(WindowNative.GetWindowHandle(this), _sizingProc, SizingSubclassId);
            _sizingProc = null;
        }
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        if (message == WmEnterSizeMove)
        {
            // 开始拖动时记下边框大小，拖动过程中不变
            _sizingFrame = Frame(WindowScale());
        }
        else if (message == WmSizing && lParam != IntPtr.Zero && Enum.IsDefined((SizingEdge)(int)wParam))
        {
            var native = Marshal.PtrToStructure<NativeRect>(lParam);
            var rect = new PixelRect(native.Left, native.Top, native.Right - native.Left, native.Bottom - native.Top);
            var kept = WindowLayout.KeepRatio(rect, (SizingEdge)(int)wParam, _sizingFrame ?? Frame(WindowScale()));
            Marshal.StructureToPtr(new NativeRect
            {
                Left = kept.X,
                Top = kept.Y,
                Right = kept.X + kept.Width,
                Bottom = kept.Y + kept.Height,
            }, lParam, false);
            return 1;
        }

        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    private PixelRect WorkArea()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        return new PixelRect(area.X, area.Y, area.Width, area.Height);
    }
}
