namespace Xiyin.Core.Theming;

public enum AppearanceTransitionKind
{
    None,

    ThemeSnapshot,
}

public static class AppearanceTransition
{
    public static bool IsDark(ThemeMode mode, bool systemIsDark) => mode switch
    {
        ThemeMode.Light => false,
        ThemeMode.Dark => true,
        _ => systemIsDark,
    };

    public static AppearanceTransitionKind Choose(AppearanceOptions from, AppearanceOptions to, bool systemIsDark) =>
        IsDark(from.Theme, systemIsDark) != IsDark(to.Theme, systemIsDark)
            ? AppearanceTransitionKind.ThemeSnapshot
            : AppearanceTransitionKind.None;
}