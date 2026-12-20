using System.Text.RegularExpressions;

namespace Xiyin.Core.Logging;

// 写入前遮掉可能的敏感信息：用户目录、32 位以上同时含字母和数字的令牌样字符串、9 到 10 位的独立数字（UID 等）
public static partial class LogRedactor
{
    public const string Mask = "***";
    public const string UserProfileToken = "%USERPROFILE%";

    private static readonly string DefaultUserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string Redact(string text, string? userProfile = null)
    {
        var profile = userProfile ?? DefaultUserProfile;
        if (!string.IsNullOrEmpty(profile))
        {
            text = text.Replace(profile, UserProfileToken, StringComparison.OrdinalIgnoreCase);
        }

        text = TokenPattern().Replace(text, m => m.Value.Any(char.IsAsciiDigit) && m.Value.Any(char.IsAsciiLetter) ? Mask : m.Value);
        return IdPattern().Replace(text, Mask);
    }

    [GeneratedRegex(@"[A-Za-z0-9_\-+]{32,}")]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"(?<![0-9])[0-9]{9,10}(?![0-9])")]
    private static partial Regex IdPattern();
}
