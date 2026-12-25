using CommunityToolkit.Mvvm.ComponentModel;
using Xiyin.Core.Community;

namespace Xiyin.Features.AccountInfo;

public sealed partial class LoginViewModel(ICommunityLogin login) : ObservableObject
{
    private const int CooldownSeconds = 60;
    private const string SendText = "获取验证码";

    private bool _closed;

    // ===== 短信登录 / 手动填写 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSms), nameof(SwitchText))]
    public partial bool IsManual { get; set; }

    public bool IsSms => !IsManual;

    public string SwitchText => IsManual ? "改用短信登录" : "改为手动填写登录信息";

    // ===== 按钮状态 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(CanSend))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend))]
    public partial bool IsVerifying { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend))]
    public partial bool IsCoolingDown { get; set; }

    public bool IsIdle => !IsBusy;

    public bool CanSend => !IsBusy && !IsVerifying && !IsCoolingDown;

    [ObservableProperty]
    public partial string SendButtonText { get; set; } = SendText;

    // ===== 状态文字：普通提示和出错二选一 =====

    [ObservableProperty]
    public partial string InfoText { get; set; } = "";

    [ObservableProperty]
    public partial string ErrorText { get; set; } = "";

    public void ToggleMode()
    {
        IsManual = !IsManual;
        Info("");
    }

    public void Close() => _closed = true;

    // 手机号不对时不打开验证
    public bool BeginCaptcha(string mobile)
    {
        if (!CommunityApi.IsValidMobile(mobile.Trim()))
        {
            Error("手机号格式不正确，请填写 11 位手机号。");
            return false;
        }

        IsVerifying = true;
        Info("请完成验证。");
        return true;
    }

    // error 为 null 表示用户关掉了验证
    public void CaptchaEnded(string? error)
    {
        IsVerifying = false;
        if (error is null)
        {
            Info("已取消验证。");
        }
        else
        {
            Error(error);
        }
    }

    public async Task<bool> SendSmsAsync(string mobile, string captchaResult)
    {
        IsVerifying = false;
        IsBusy = true;
        Info("正在发送验证码…");

        CommunityResult<bool> result;
        try
        {
            result = await Task.Run(() => login.SendSmsCodeAsync(mobile, captchaResult));
        }
        catch (Exception e)
        {
            Error("发送失败：" + e.Message);
            return false;
        }
        finally
        {
            IsBusy = false;
        }

        if (!result.IsSuccess)
        {
            Error("发送失败：" + CommunityText.Describe(result) + "。");
            return false;
        }

        Info("验证码已发送。");
        _ = CooldownAsync();
        return true;
    }

    public Task<LoginOutcome?> LoginAsync(string mobile, string code) =>
        RunAsync("正在登录…", () => login.LoginWithSmsAsync(mobile, code));

    public Task<LoginOutcome?> SaveManualAsync(string token, string deviceId) =>
        RunAsync("正在读取角色…", () => login.SaveManualAsync(token, deviceId));

    private async Task<LoginOutcome?> RunAsync(string busyText, Func<Task<LoginOutcome>> work)
    {
        IsBusy = true;
        Info(busyText);

        LoginOutcome outcome;
        try
        {
            outcome = await Task.Run(work);
        }
        catch (Exception e)
        {
            Error("发生错误：" + e.Message);
            return null;
        }
        finally
        {
            IsBusy = false;
        }

        if (outcome.IsSaved)
        {
            Info(outcome.Message);
        }
        else
        {
            Error(outcome.Message);
        }

        return outcome;
    }

    private async Task CooldownAsync()
    {
        IsCoolingDown = true;
        try
        {
            for (var left = CooldownSeconds; left > 0 && !_closed; left--)
            {
                SendButtonText = $"{left} 秒后重发";
                await Task.Delay(1000);
            }
        }
        finally
        {
            SendButtonText = SendText;
            IsCoolingDown = false;
        }
    }

    private void Info(string text)
    {
        InfoText = text;
        ErrorText = "";
    }

    private void Error(string text)
    {
        ErrorText = text;
        InfoText = "";
    }
}
