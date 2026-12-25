using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.Logging;

namespace Xiyin.Controls;

// 所有弹窗都从这里显示：样式和深浅色一致，没能显示时写日志并当作取消
public static class Dialogs
{
    public static ContentDialog Create(
        string title,
        object content,
        string primary,
        string close = "取消",
        ContentDialogButton defaultButton = ContentDialogButton.Primary) => new()
    {
        Title = title,
        Content = content,
        PrimaryButtonText = primary,
        CloseButtonText = close,
        DefaultButton = defaultButton,
    };

    // owner：弹窗所在页面里的元素；logArea：没能显示时写在日志里的分类
    public static Task<ContentDialogResult> ShowAsync(ContentDialog dialog, FrameworkElement owner, string logArea) =>
        ShowAsync(dialog, owner.XamlRoot, owner.ActualTheme, logArea);

    public static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog, XamlRoot root, ElementTheme theme, string logArea)
    {
        dialog.XamlRoot = root;
        dialog.RequestedTheme = theme;
        dialog.Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        KeepDefaultAccent(dialog);
        try
        {
            return await dialog.ShowAsync();
        }
        catch (Exception e)
        {
            Log.Warning(logArea, "对话框没能显示", e);
            return ContentDialogResult.None;
        }
    }

    // 焦点移到别的按钮时，系统会去掉默认按钮的主题色；直接指定样式就不会变
    private static void KeepDefaultAccent(ContentDialog dialog)
    {
        var accent = (Style)Application.Current.Resources["AccentButtonStyle"];
        switch (dialog.DefaultButton)
        {
            case ContentDialogButton.Primary:
                dialog.PrimaryButtonStyle = accent;
                break;

            case ContentDialogButton.Secondary:
                dialog.SecondaryButtonStyle = accent;
                break;

            case ContentDialogButton.Close:
                dialog.CloseButtonStyle = accent;
                break;
        }
    }
}
