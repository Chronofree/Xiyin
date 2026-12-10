using System.Diagnostics;
using Microsoft.UI.Windowing;
using Microsoft.Windows.System.Power;
using Xiyin.Core.Game;
using Xiyin.Core.Wallpaper;
using Xiyin.Features.Launcher;
using Xiyin.Themes;

namespace Xiyin;

// 主窗口：视频壁纸的播放和暂停
public sealed partial class MainWindow
{
    private void UpdateVideo()
    {
        if (_released)
        {
            return;
        }

        var video = _wallpaperService.CurrentVideoPath;
        var conditions = new VideoConditions
        {
            HasVideo = video is not null,
            IsWindowVisible = IsWindowShown(),
            IsGameRunning = _gameWatcher.State == GameRunState.Running,
            IsEnergySaverOn = PowerManager.EnergySaverStatus == EnergySaverStatus.On,
            AnimationsEnabled = MotionHelper.AnimationsEnabled,
            IsOnHomePage = ContentFrame.Content is HomePage,
            ManuallyPaused = _wallpaperSettings.Get().ManuallyPaused,
        };

        var action = VideoPlaybackPolicy.Decide(conditions);
        if (_lastVideo == (video, action))
        {
            return;
        }

        _lastVideo = (video, action);
        Debug.WriteLine($"[汐音·视频] {action}：{conditions}");

        Wallpaper.SetVideo(video);
        Wallpaper.UpdateVideo(action);
    }

    private bool IsWindowShown() =>
        AppWindow.IsVisible
        && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    private void OnWindowStateMayHaveChanged()
    {
        var shown = IsWindowShown();
        if (shown == _lastWindowShown)
        {
            return;
        }

        _lastWindowShown = shown;
        UpdateVideo();
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs e)
    {
        if (e.DidPresenterChange || e.DidVisibilityChange || e.DidSizeChange)
        {
            OnWindowStateMayHaveChanged();
        }

        if (e.DidPresenterChange || e.DidSizeChange || e.DidPositionChange)
        {
            RecordNormalBounds();
        }
    }

    private void OnEnergySaverStatusChanged(object? sender, object e) =>
        DispatcherQueue.TryEnqueue(UpdateVideo);
}
