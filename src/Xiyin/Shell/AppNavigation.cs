using Microsoft.Extensions.DependencyInjection;
using Xiyin.Services;

namespace Xiyin.Shell;

// 从页面里跳到另一个页面
public static class AppNavigation
{
    public static void Go(AppPage page) =>
        App.Services.GetRequiredService<WindowHost>().Current?.NavigateTo(page);
}
