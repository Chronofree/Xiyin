namespace Xiyin.Core.Theming;

public static class AppearanceTransition
{
    /// <summary>实际用深色还是浅色；变了才需要深浅过渡</summary>
    public static bool IsDark(ThemeMode mode, bool wallpaperIsBright) => mode switch
    {
        ThemeMode.Light => false,
        ThemeMode.Wallpaper => !wallpaperIsBright,
        _ => true,
    };
}
