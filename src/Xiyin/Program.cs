using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Xiyin.Background;
using Xiyin.Core.AppUpdate;
using Xiyin.Core.Lifecycle;
using Xiyin.Services;

namespace Xiyin;

public static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // 安装更新：不显示窗口，替换完程序文件就退出
        if (ApplyUpdateRequest.IsRequested(args))
        {
            return UpdateApplier.Run(args);
        }

        if (ProcessRoles.FromArguments(args) == ProcessRole.Background)
        {
            return BackgroundHost.Run();
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
        return 0;
    }
}