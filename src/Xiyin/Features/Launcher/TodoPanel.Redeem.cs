using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Xiyin.Core.Logging;
using Xiyin.Themes;

namespace Xiyin.Features.Launcher;

// 待办列表最上面的前瞻兑换码：复制、标记已兑换、收起
public sealed partial class TodoPanel
{
    private int _copyVersion;
    private Storyboard? _fold;

    private void Code_PointerEntered(object sender, PointerRoutedEventArgs e) => SetHovered(sender, true);

    private void Code_PointerExited(object sender, PointerRoutedEventArgs e) => SetHovered(sender, false);

    private static void SetHovered(object sender, bool hovered)
    {
        if (sender is Button { Tag: RedeemRow row })
        {
            row.IsHovered = hovered;
        }
    }

    // 只复制，不标记：切到游戏里不一定兑换成功
    private async void Code_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: RedeemRow row })
        {
            return;
        }

        foreach (var other in ViewModel.RedeemRows)
        {
            other.Result = "";
        }

        row.Result = Copy(row.Code) ? RedeemRow.Copied : RedeemRow.CopyFailed;
        var version = ++_copyVersion;
        await Task.Delay(Motion.CopiedHold);
        if (version == _copyVersion)
        {
            row.Result = "";
        }
    }

    private static bool Copy(string code)
    {
        try
        {
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetText(code);
            Clipboard.SetContent(package);
            Clipboard.Flush();
            return true;
        }
        catch (Exception e)
        {
            Log.Warning("兑换码", "复制失败", e);
            return false;
        }
    }

    private async void Used_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: RedeemRow row } box)
        {
            return;
        }

        var used = box.IsChecked == true;
        MotionHelper.PlayPop(box, Motion.CheckPopScale);
        if (!await ViewModel.SetRedeemUsedAsync(row, used))
        {
            box.IsChecked = !used;
            return;
        }

        // 全部标记后停一会儿再收起；这时取消了标记就不收
        if (used && ViewModel.CanFoldRedeem)
        {
            if (MotionHelper.AnimationsEnabled)
            {
                await Task.Delay(Motion.CheckHold);
            }

            if (ViewModel.CanFoldRedeem && !ViewModel.IsRedeemFolded)
            {
                Fold(true);
            }
        }
    }

    private void Redeem_Click(object sender, RoutedEventArgs e) => Fold(!ViewModel.IsRedeemFolded);

    // ===== 收起和展开的动画 =====

    // 高度逐渐变化，同时淡入淡出
    private void Fold(bool folded)
    {
        StopFold();
        if (!IsLoaded || !MotionHelper.AnimationsEnabled)
        {
            ViewModel.IsRedeemFolded = folded;
            return;
        }

        ViewModel.IsRedeemFolding = folded;
        ViewModel.IsRedeemFolded = folded;
        UpdateLayout();

        var height = CodePart.ActualHeight;
        var (from, to) = folded ? (height, 0d) : (0d, height);
        CodePart.Clip = new RectangleGeometry { Rect = new Rect(0, 0, CodePart.ActualWidth, from) };
        CodePart.Height = to;
        CodePart.IsHitTestVisible = !folded;
        CodePart.SizeChanged += OnFoldSizeChanged;
        MotionHelper.AnimateOpacity(CodePart, folded ? 1f : 0f, folded ? 0f : 1f, Motion.Standard);

        _fold = new Storyboard();
        MotionHelper.AddTo(_fold, CodePart, "Height", from, to, Motion.Standard, dependent: true);
        _fold.Completed += (sender, _) =>
        {
            if (ReferenceEquals(sender, _fold))
            {
                StopFold();
            }
        };
        _fold.Begin();
    }

    // 播完或中途关掉列表：恢复成平时的样子
    private void StopFold()
    {
        if (_fold is null)
        {
            return;
        }

        // 先隐藏再恢复高度，免得闪一下
        ViewModel.IsRedeemFolding = false;
        CodePart.SizeChanged -= OnFoldSizeChanged;
        _fold.Stop();
        _fold = null;
        CodePart.Height = double.NaN;
        CodePart.Clip = null;
        CodePart.IsHitTestVisible = true;
        MotionHelper.AnimateOpacity(CodePart, 1f, 1f, TimeSpan.Zero);
    }

    // 变矮时挡住超出的部分
    private void OnFoldSizeChanged(object sender, SizeChangedEventArgs e) =>
        CodePart.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
}
