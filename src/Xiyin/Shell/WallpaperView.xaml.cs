using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using Xiyin.Core.Logging;
using Xiyin.Core.Wallpaper;
using Xiyin.Themes;

namespace Xiyin.Shell;

public sealed partial class WallpaperView : UserControl
{
    private const int MaxDecodeWidth = 3840;

    private static readonly TimeSpan VideoWarmup = TimeSpan.FromMilliseconds(100);

    private Border _front;
    private Border _back;
    private string? _path;
    private int _decodedWidth;

    // ===== 宣传标题图 =====
    private string? _sloganPath;
    private int _sloganDecodedWidth;

    // ===== 视频 =====
    private MediaPlayer? _player;
    private MediaSource? _source;
    private string? _videoPath;
    private string? _openedPath;
    private string? _failedPath;
    private VideoAction _videoAction = VideoAction.Release;
    private bool _revealed;
    private bool _atFirstFrame;
    private bool _blurred;
    private bool _hiddenForSnapshot;
    private int _playerVersion;
    private int _revealVersion;
    private double _videoWidth;
    private double _videoHeight;

    public WallpaperView()
    {
        InitializeComponent();
        _front = ImageA;
        _back = ImageB;

        if (MotionHelper.AnimationsEnabled)
        {
            ImageA.OpacityTransition = new ScalarTransition { Duration = Motion.Wallpaper };
            ImageB.OpacityTransition = new ScalarTransition { Duration = Motion.Wallpaper };
            Overlay.OpacityTransition = new ScalarTransition { Duration = Motion.Wallpaper };

            ImageLayer.OpacityTransition = new ScalarTransition { Duration = Motion.Wallpaper };
            SloganLayer.OpacityTransition = new ScalarTransition { Duration = Motion.Wallpaper };
        }

        SizeChanged += OnSizeChanged;
    }

    // ===================== 静态图 =====================

    public async Task ShowAsync(string? path)
    {
        // 正显示着这张（切过去又马上切回来），不再淡化一遍
        if (path is not null && path == _path && TargetWidth() == _decodedWidth && BrushOf(_front).ImageSource is not null)
        {
            return;
        }

        _path = path;
        if (path is null)
        {
            _front.Opacity = 0;
            return;
        }

        var width = TargetWidth();
        var bitmap = await LoadAsync(path, width);

        if (bitmap is null || _path != path)
        {
            return;
        }

        var instant = BrushOf(_front).ImageSource is null;

        _decodedWidth = width;
        BrushOf(_back).ImageSource = bitmap;
        if (instant)
        {
            SetOpacityInstantly(_back, 1);
        }
        else
        {
            _back.Opacity = 1;
        }
        _front.Opacity = 0;
        (_front, _back) = (_back, _front);

        if (instant)
        {
            await WaitForRenderAsync();
            return;
        }

        await Task.Delay(Motion.Wallpaper);
        if (_back.Opacity == 0)
        {
            BrushOf(_back).ImageSource = null;
        }
    }

    /// <summary>先读好图，之后用 ShowAtOnce 显示；读不出来时返回 null</summary>
    public Task<BitmapImage?> LoadAsync(string path) => LoadAsync(path, TargetWidth());

    /// <summary>直接换图，不淡化：和深浅主题一起换时用</summary>
    public void ShowAtOnce(string path, BitmapImage bitmap)
    {
        _path = path;
        _decodedWidth = bitmap.DecodePixelWidth;
        BrushOf(_back).ImageSource = bitmap;
        SetOpacityInstantly(_back, 1);
        SetOpacityInstantly(_front, 0);
        (_front, _back) = (_back, _front);
        BrushOf(_back).ImageSource = null;
    }

    private static void SetOpacityInstantly(UIElement element, double opacity)
    {
        var transition = element.OpacityTransition;
        element.OpacityTransition = null;
        element.Opacity = opacity;

        _ = RestoreTransitionAsync();

        async Task RestoreTransitionAsync()
        {
            await WaitForRenderAsync();
            element.OpacityTransition = transition;
        }
    }

    private ImageBrush BrushOf(Border border) => border == ImageA ? BrushA : BrushB;

    public void SetBlurred(bool blurred)
    {
        Overlay.Opacity = blurred ? 1 : 0;
        _blurred = blurred;
        UpdateVideoLayer();
        UpdateSloganLayer();
    }

    // ===================== 宣传标题图 =====================

    public async Task ShowSloganAsync(string? path)
    {
        _sloganPath = path;
        if (path is null)
        {
            UpdateSloganLayer();
            return;
        }

        var width = TargetWidth();
        var bitmap = await LoadAsync(path, width);
        if (bitmap is null || _sloganPath != path)
        {
            return;
        }

        _sloganDecodedWidth = width;
        SloganBrush.ImageSource = bitmap;
        UpdateSloganLayer();
    }

    // 有标题图、而且在主页时显示
    private void UpdateSloganLayer() =>
        SloganLayer.Opacity = _sloganPath is not null && SloganBrush.ImageSource is not null && !_blurred ? 1 : 0;

    private async void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        LayoutVideo();

        if (_path is { } path && _decodedWidth > 0 && TargetWidth() > _decodedWidth * 1.2)
        {
            await ShowAsync(path);
        }

        if (_sloganPath is { } slogan && _sloganDecodedWidth > 0 && TargetWidth() > _sloganDecodedWidth * 1.2)
        {
            await ShowSloganAsync(slogan);
        }
    }

    private int TargetWidth()
    {
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var width = ActualWidth > 0 ? ActualWidth : 1280;
        return (int)Math.Min(MaxDecodeWidth, Math.Ceiling(width * scale));
    }

    private static async Task<BitmapImage?> LoadAsync(string path, int width)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(path);
            using var stream = await file.OpenReadAsync();
            var bitmap = new BitmapImage
            {
                DecodePixelWidth = width,
                DecodePixelType = DecodePixelType.Physical,
            };
            await bitmap.SetSourceAsync(stream);
            return bitmap;
        }
        catch (Exception)
        {
            // 文件不存在、被占用、格式不支持
            return null;
        }
    }

    // ===================== 视频 =====================

    public void SetVideo(string? path)
    {
        if (path == _videoPath)
        {
            return;
        }

        _videoPath = path;

        if (_openedPath is not null && _openedPath != path)
        {
            ReleasePlayer();
        }
    }

    public void UpdateVideo(VideoAction action)
    {
        _videoAction = action;

        switch (action)
        {
            case VideoAction.Release:
                ReleasePlayer();
                break;

            case VideoAction.Pause:
                if (_player is { } paused)
                {
                    PauseAndRewind(paused);
                }
                break;

            case VideoAction.Play:
                if (_player is { } player)
                {
                    var playing = player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
                    if (!(_revealed && playing))
                    {
                        _ = RevealAsync(player, _playerVersion);
                    }
                }
                else if (_openedPath is null && _videoPath is { } path && path != _failedPath)
                {
                    _ = OpenPlayerAsync(path);
                }
                break;
        }

        UpdateVideoLayer();
    }

    public void HideVideoForSnapshot()
    {
        _hiddenForSnapshot = true;

        _atFirstFrame = false;
        VideoLayer.Visibility = Visibility.Collapsed;
    }

    public void RestoreVideoAfterSnapshot()
    {
        _hiddenForSnapshot = false;
        UpdateVideoLayer();
    }

    private void LayoutVideo()
    {
        if (_videoWidth <= 0 || _videoHeight <= 0 || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var scale = Math.Max(ActualWidth / _videoWidth, ActualHeight / _videoHeight);
        var width = _videoWidth * scale;
        var height = _videoHeight * scale;

        VideoLayer.Width = width;
        VideoLayer.Height = height;
        Canvas.SetLeft(VideoLayer, (ActualWidth - width) / 2);
        Canvas.SetTop(VideoLayer, (ActualHeight - height) / 2);
    }

    private async Task OpenPlayerAsync(string path)
    {
        var version = ++_playerVersion;
        _openedPath = path;
        _revealed = false;
        _atFirstFrame = false;

        StorageFile file;
        try
        {
            file = await StorageFile.GetFileFromPathAsync(path);
        }
        catch (Exception ex)
        {
            Log.Warning("视频", "打不开视频文件", ex);
            if (version == _playerVersion)
            {
                _failedPath = path;
                _openedPath = null;
            }
            return;
        }

        if (version != _playerVersion)
        {
            return;
        }

        var source = MediaSource.CreateFromStorageFile(file);
        var list = new MediaPlaybackList { AutoRepeatEnabled = true };
        list.Items.Add(new MediaPlaybackItem(source));

        var player = new MediaPlayer
        {
            IsMuted = true,
            AutoPlay = false,
        };
        player.CommandManager.IsEnabled = false;

        player.MediaOpened += (sender, _) =>
        {
            var videoWidth = sender.PlaybackSession.NaturalVideoWidth;
            var videoHeight = sender.PlaybackSession.NaturalVideoHeight;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (version != _playerVersion)
                {
                    return;
                }

                _videoWidth = videoWidth;
                _videoHeight = videoHeight;
                LayoutVideo();
            });
        };

        // 解码失败（例如缺少解码器）：释放，退回静态图
        player.MediaFailed += (_, e) =>
        {
            Log.Warning("视频", $"播放失败：{e.Error}，{e.ErrorMessage}");
            DispatcherQueue.TryEnqueue(() =>
            {
                if (version == _playerVersion)
                {
                    _failedPath = path;
                    ReleasePlayer();
                }
            });
        };

        _player = player;
        _source = source;
        UpdateVideoLayer();

        player.Source = list;
        VideoLayer.SetMediaPlayer(player);

        if (_videoAction == VideoAction.Play)
        {
            _ = RevealAsync(player, version);
        }
    }

    private async Task RevealAsync(MediaPlayer player, int version)
    {
        var reveal = ++_revealVersion;
        bool StillCurrent() => version == _playerVersion && reveal == _revealVersion;

        if (!_atFirstFrame)
        {
            var warmFrom = player.PlaybackSession.Position;
            player.Play();
            var warmed = await WaitForPositionChangeAsync(player, warmFrom, TimeSpan.FromSeconds(3));
            if (!StillCurrent())
            {
                return;
            }

            if (!warmed)
            {
                Log.Warning("视频", "视频一直没开始播放，继续显示静态图");
                player.Pause();
                return;
            }

            await Task.Delay(VideoWarmup);
            if (!StillCurrent())
            {
                return;
            }

            await SeekToStartAsync(player);
            if (!StillCurrent())
            {
                return;
            }

            _atFirstFrame = true;
        }

        if (_videoAction != VideoAction.Play || _blurred)
        {
            return;
        }

        _revealed = true;
        UpdateVideoLayer();
        _atFirstFrame = false;
        player.Play();
    }

    private void PauseAndRewind(MediaPlayer player)
    {
        var reveal = ++_revealVersion;
        _revealed = false;
        player.Pause();

        _ = RewindLaterAsync(player, _playerVersion, reveal);
    }

    private async Task RewindLaterAsync(MediaPlayer player, int version, int reveal)
    {
        await Task.Delay(Motion.Wallpaper);
        if (version != _playerVersion || reveal != _revealVersion)
        {
            return;
        }

        await SeekToStartAsync(player);
        if (version != _playerVersion || reveal != _revealVersion)
        {
            return;
        }

        _atFirstFrame = !_hiddenForSnapshot;
    }

    private static async Task<bool> WaitForPositionChangeAsync(MediaPlayer player, TimeSpan from, TimeSpan timeout)
    {
        var session = player.PlaybackSession;
        var moved = new TaskCompletionSource();

        void OnPositionChanged(MediaPlaybackSession s, object args)
        {
            if (s.Position != from)
            {
                moved.TrySetResult();
            }
        }

        session.PositionChanged += OnPositionChanged;
        var finished = await Task.WhenAny(moved.Task, Task.Delay(timeout));
        session.PositionChanged -= OnPositionChanged;

        return finished == moved.Task;
    }

    private static async Task SeekToStartAsync(MediaPlayer player)
    {
        player.Pause();

        var session = player.PlaybackSession;
        var seeked = new TaskCompletionSource();

        void OnSeekCompleted(MediaPlaybackSession s, object args) => seeked.TrySetResult();

        session.SeekCompleted += OnSeekCompleted;
        session.Position = TimeSpan.Zero;
        await Task.WhenAny(seeked.Task, Task.Delay(500));
        session.SeekCompleted -= OnSeekCompleted;

        await Task.Delay(50);
    }

    private static Task WaitForRenderAsync()
    {
        var done = new TaskCompletionSource();
        var frames = 0;

        void OnRendering(object? sender, object e)
        {
            if (++frames < 2)
            {
                return;
            }

            CompositionTarget.Rendering -= OnRendering;
            done.TrySetResult();
        }

        CompositionTarget.Rendering += OnRendering;

        return Task.WhenAny(done.Task, Task.Delay(100)).ContinueWith(
            _ => CompositionTarget.Rendering -= OnRendering,
            TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void ReleasePlayer()
    {
        ++_playerVersion;
        ++_revealVersion;
        _openedPath = null;
        _revealed = false;
        _atFirstFrame = false;

        if (_player is not { } player)
        {
            UpdateVideoLayer();
            return;
        }

        var source = _source;
        _player = null;
        _source = null;
        player.Pause();
        UpdateVideoLayer();
        _ = DisposePlayerAsync(player, source);
    }

    private async Task DisposePlayerAsync(MediaPlayer player, MediaSource? source)
    {
        await Task.Delay(Motion.Wallpaper);

        if (VideoLayer.MediaPlayer == player)
        {
            VideoLayer.SetMediaPlayer(null);
        }

        if (_player is null)
        {
            VideoLayer.Visibility = Visibility.Collapsed;
        }

        player.Source = null;
        source?.Dispose();
        player.Dispose();

        GC.Collect();
    }

    private void UpdateVideoLayer()
    {
        if (_hiddenForSnapshot)
        {
            VideoLayer.Visibility = Visibility.Collapsed;
        }
        else if (_player is not null)
        {
            VideoLayer.Visibility = Visibility.Visible;
        }

        ImageLayer.Opacity = _player is not null && _revealed && !_blurred ? 0 : 1;
    }
}