namespace Xiyin.Core.Storage;

public static class SettingKeys
{
    public const string GameDirectory = "game.directory";
    public const string GameInstallInfo = "game.install_info";
    public const string LaunchGraphicsApi = "launch.graphics_api";
    public const string LaunchExtraArguments = "launch.extra_arguments";
    public const string LaunchBundle = "launch.bundle";
    public const string LaunchProgram = "launch.program";
    public const string LaunchCustomProgram = "launch.custom_program";
    public const string AppearanceTheme = "appearance.theme";
    public const string AppearanceWallpaperIsBright = "appearance.wallpaper_is_bright";
    public const string AppearanceAccentColor = "appearance.accent_color";
    public const string AppearanceTextColorDark = "appearance.text_color_dark";
    public const string AppearanceTextColorLight = "appearance.text_color_light";
    public const string WallpaperSource = "wallpaper.source";
    public const string WallpaperCustomPath = "wallpaper.custom_path";
    public const string WallpaperPlayVideo = "wallpaper.play_video";
    public const string WallpaperManuallyPaused = "wallpaper.manually_paused";
    public const string HomeShowInfoCard = "home.show_info_card";
    public const string WindowCloseAction = "window.close_action";
    public const string WindowPlacement = "window.placement";
    public const string GachaLastLink = "gacha.last_link";
    public const string GachaLastUpdate = "gacha.last_update";
    public const string GachaSelectedPlayer = "gacha.selected_player";
    public const string GachaBeginnerExpanded = "gacha.beginner_expanded";
    public const string GachaSkipCopyLinkWarning = "gacha.skip_copy_link_warning";
    public const string GachaSkipFirstFiveStar = "gacha.skip_first_five_star";
    public const string GachaSkipFirstFiveStarPools = "gacha.skip_first_five_star_pools";
    public const string CommunityAutoSign = "community.auto_sign";
    public const string CommunitySignLastDone = "community.sign.last_done";
    public const string CommunitySignReport = "community.sign.report";
    public const string CommunitySelectedAccount = "community.selected_account";
    public const string CommunityTowerLastDone = "community.tower.last_done";
    public const string CommunityBriefingLastDone = "community.briefing.last_done";

    // 沿用以前只有深塔提醒时的名字，更新后不会重复提醒
    public const string TodoReminded = "community.tower.reminded";
    public const string TodoDone = "todo.done";
    public const string TodoMuted = "todo.muted";
    public const string RedeemState = "redeem.state";
    public const string ResourceLastCheck = "resource.last_check";
    public const string ResourceSpeedLimit = "resource.speed_limit";
    public const string ResourcePausePredownloadInGame = "resource.pause_predownload_in_game";
    public const string ResourceInstall = "resource.install";
    public const string ResourcePaused = "resource.paused";
    public const string ResourceDiscard = "resource.discard";
    public const string ResourceModeRequest = "resource.mode_request";
    public const string ResourceLastMode = "resource.last_mode";
    public const string AppUpdateAutoCheck = "app_update.auto_check";
    public const string AppUpdateLastCheck = "app_update.last_check";
    public const string AppUpdateIgnored = "app_update.ignored";
    public const string AppUpdateNotes = "app_update.notes";
    public const string CacheAutoClean = "cache.auto_clean";
    public const string CacheAutoCleanSince = "cache.auto_clean_since";
    public const string CacheAutoCleanLast = "cache.auto_clean_last";
    public const string CacheWallpaperUsed = "cache.wallpaper_used";
}