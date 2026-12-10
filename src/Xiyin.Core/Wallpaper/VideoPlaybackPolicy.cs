namespace Xiyin.Core.Wallpaper;

public enum VideoAction
{
    /// <summary>播放</summary>
    Play,

    /// <summary>暂停</summary>
    Pause,

    /// <summary>释放播放器</summary>
    Release,
}

public sealed record VideoConditions
{
    public bool HasVideo { get; init; } = true;

    public bool IsWindowVisible { get; init; } = true;

    public bool IsGameRunning { get; init; }

    public bool IsEnergySaverOn { get; init; }

    public bool AnimationsEnabled { get; init; } = true;

    public bool IsOnHomePage { get; init; } = true;

    public bool ManuallyPaused { get; init; }
}

public static class VideoPlaybackPolicy
{
    public static VideoAction Decide(VideoConditions c)
    {
        if (!c.HasVideo
            || !c.IsWindowVisible
            || c.IsGameRunning
            || c.IsEnergySaverOn
            || !c.AnimationsEnabled)
        {
            return VideoAction.Release;
        }

        if (c.ManuallyPaused || !c.IsOnHomePage)
        {
            return VideoAction.Pause;
        }

        return VideoAction.Play;
    }
}