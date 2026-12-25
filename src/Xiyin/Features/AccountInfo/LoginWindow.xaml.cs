using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Windows.Graphics;
using WinRT.Interop;
using Xiyin.Core.Community;
using Xiyin.Core.Windowing;

namespace Xiyin.Features.AccountInfo;

// 登录窗口：短信登录（滑块验证在网页里完成）或手动填写已有的登录信息
public sealed partial class LoginWindow : Window
{
    // 宽、高，按 100% 缩放
    private const int DefaultWidth = 440;
    private const int DefaultHeight = 700;

    private const string AssetHost = "xiyin-assets.example";

    private static LoginWindow? _current;

    private bool _pageReady;
    private bool _showWhenReady;
    private bool _closed;

    // 保存成功后通知账号信息页切到这个账号
    public static event Action<LoginOutcome>? AccountSaved;

    public LoginViewModel ViewModel { get; } = App.Services.GetRequiredService<LoginViewModel>();

    private LoginWindow(ElementTheme theme, XamlRoot owner)
    {
        InitializeComponent();
        Root.RequestedTheme = theme;
        SystemBackdrop = new MicaBackdrop();
        AppWindow.SetIcon("Assets/AppIcon.ico");

        PlaceOver(owner);

        Captcha.WebMessageReceived += OnWebMessage;
        Closed += OnClosed;
    }

    // owner：打开它的窗口，登录窗口放在它中间
    public static void Open(ElementTheme theme, XamlRoot owner)
    {
        _current ??= new LoginWindow(theme, owner);
        _current.Activate();
    }

    private void PlaceOver(XamlRoot root)
    {
        var owner = AppWindow.GetFromWindowId(root.ContentIslandEnvironment.AppWindowId);
        var area = DisplayArea.GetFromWindowId(owner.Id, DisplayAreaFallback.Nearest).WorkArea;
        var scale = root.RasterizationScale;
        var target = WindowLayout.CenterOver(
            WindowLayout.ToPixels(DefaultWidth, scale),
            WindowLayout.ToPixels(DefaultHeight, scale),
            new PixelRect(owner.Position.X, owner.Position.Y, owner.Size.Width, owner.Size.Height),
            new PixelRect(area.X, area.Y, area.Width, area.Height));
        var rect = new RectInt32(target.X, target.Y, target.Width, target.Height);

        // 移到缩放不同的屏幕时系统会改窗口大小，再设一次
        var dpi = GetDpiForWindow(WindowNative.GetWindowHandle(this));
        AppWindow.MoveAndResize(rect);
        if (GetDpiForWindow(WindowNative.GetWindowHandle(this)) != dpi)
        {
            AppWindow.MoveAndResize(rect);
        }
    }

    public Visibility Has(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true;
        ViewModel.Close();
        Captcha.WebMessageReceived -= OnWebMessage;
        Closed -= OnClosed;
        Captcha.Close();
        _current = null;
    }

    private void Switch_Click(object sender, RoutedEventArgs e) => ViewModel.ToggleMode();

    private void SendButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.BeginCaptcha(MobileBox.Text))
        {
            _ = ShowCaptchaAsync();
        }
    }

    private void LoginButton_Click(object sender, RoutedEventArgs e) => _ = LoginAsync();

    private void SaveButton_Click(object sender, RoutedEventArgs e) => _ = SaveManualAsync();

    // ===== 滑块验证 =====

    private async Task ShowCaptchaAsync()
    {
        Captcha.Visibility = Visibility.Visible;

        if (Captcha.CoreWebView2 is null)
        {
            try
            {
                await Captcha.EnsureCoreWebView2Async();
            }
            catch (Exception e)
            {
                HideCaptcha("无法加载验证页面：" + e.Message);
                return;
            }

            if (_closed || Captcha.CoreWebView2 is not { } core)
            {
                return;
            }

            core.SetVirtualHostNameToFolderMapping(
                AssetHost,
                Path.Combine(AppContext.BaseDirectory, "Assets", "Community"),
                CoreWebView2HostResourceAccessKind.Allow);
            _showWhenReady = true;
            core.Navigate($"https://{AssetHost}/captcha.html");
            return;
        }

        if (_pageReady)
        {
            await Captcha.ExecuteScriptAsync("window.showCaptcha()");
        }
        else
        {
            _showWhenReady = true;
        }
    }

    private void OnWebMessage(WebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        string type;
        string data;
        try
        {
            using var document = JsonDocument.Parse(args.TryGetWebMessageAsString());
            type = document.RootElement.GetProperty("type").GetString() ?? "";
            data = document.RootElement.GetProperty("data").GetString() ?? "";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or ArgumentException or InvalidOperationException)
        {
            return;
        }

        switch (type)
        {
            case "ready":
                _pageReady = true;
                if (_showWhenReady)
                {
                    _showWhenReady = false;
                    _ = sender.ExecuteScriptAsync("window.showCaptcha()");
                }
                break;
            case "success":
                Captcha.Visibility = Visibility.Collapsed;
                _ = SendSmsAsync(data);
                break;
            case "error":
                HideCaptcha("验证失败：" + data);
                break;
            case "close":
                HideCaptcha(null);
                break;
        }
    }

    private void HideCaptcha(string? error)
    {
        Captcha.Visibility = Visibility.Collapsed;
        ViewModel.CaptchaEnded(error);
    }

    // ===== 发送验证码与登录 =====

    private async Task SendSmsAsync(string captchaResult)
    {
        var sent = await ViewModel.SendSmsAsync(MobileBox.Text, captchaResult);
        if (_closed)
        {
            return;
        }

        _ = Captcha.ExecuteScriptAsync("window.resetCaptcha()");
        if (sent)
        {
            CodeBox.Focus(FocusState.Programmatic);
        }
    }

    private async Task LoginAsync() => Finish(await ViewModel.LoginAsync(MobileBox.Text, CodeBox.Text));

    private async Task SaveManualAsync() => Finish(await ViewModel.SaveManualAsync(TokenBox.Password, DeviceBox.Password));

    // 保存成功：通知页面并关闭窗口
    private void Finish(LoginOutcome? outcome)
    {
        if (_closed || outcome is not { IsSaved: true })
        {
            return;
        }

        AccountSaved?.Invoke(outcome);
        Close();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
