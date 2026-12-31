using System.Security.Cryptography;
using System.Text;

namespace Xiyin.Core.Lifecycle;

public sealed class LifecycleNames
{
    public LifecycleNames(string dataDirectory)
    {
        var scope = ScopeOf(dataDirectory);
        Background = $@"Local\Xiyin.{scope}.Background";
        Exit = $@"Local\Xiyin.{scope}.Exit";
        LaunchBegan = $@"Local\Xiyin.{scope}.LaunchBegan";
        Collapsed = $@"Local\Xiyin.{scope}.Collapsed";
        ResourcePipe = $"Xiyin.{scope}.Resource";
        DatabaseBackup = $@"Local\Xiyin.{scope}.DatabaseBackup";
    }

    public string Background { get; }

    public string Exit { get; }

    public string LaunchBegan { get; }

    public string Collapsed { get; }

    // 资源任务的命名管道（管道名不带 Local\ 前缀）
    public string ResourcePipe { get; }

    // 备份数据库时的锁
    public string DatabaseBackup { get; }

    public static string ScopeOf(string dataDirectory)
    {
        var normalized = Path.GetFullPath(dataDirectory).TrimEnd('\\', '/').ToUpperInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hash, 0, 4);
    }
}