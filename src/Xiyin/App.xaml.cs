using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Xiyin.Core;
using Xiyin.Core.Community;
using Xiyin.Core.Gacha;
using Xiyin.Core.Game;
using Xiyin.Core.Lifecycle;
using Xiyin.Core.Logging;
using Xiyin.Core.PlayTime;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Features.AccountInfo;
using Xiyin.Features.Gacha;
using Xiyin.Features.Launcher;
using Xiyin.Features.PlayTime;
using Xiyin.Features.Resource;
using Xiyin.Features.Screenshot;
using Xiyin.Features.Setting;
using Xiyin.Services;

namespace Xiyin;

public partial class App : Application
{
    private const string InstanceKey = "main";

    private DispatcherQueue? _dispatcher;

    public static IServiceProvider Services { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
    }

    protected override async void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        var main = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (!main.IsCurrent)
        {
            AllowSetForegroundWindow(main.ProcessId);
            await main.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
            Environment.Exit(0);
            return;
        }

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        Services = ConfigureServices();
        Log.Start(Services.GetRequiredService<DataPaths>().LogDirectory, LogRoles.Ui, GachaTransfer.EntryVersion());
        UnhandledException += (_, e) =>
        {
            Log.Error("崩溃", "界面线程未处理的异常", e.Exception);
            Log.Flush();
        };

        // 要在读取数据库和启动后台之前
        var background = Services.GetRequiredService<BackgroundLink>();
        if (!DatabaseRecoveryPrompt.Run(Services.GetRequiredService<IDatabaseRecovery>(), background))
        {
            Log.Shutdown();
            Environment.Exit(0);
            return;
        }

        _dispatcher = dispatcher;
        AppInstance.GetCurrent().Activated += OnRedirected;
        background.EnsureBackground();
        background.OnExitAll(() => dispatcher.TryEnqueue(() => Services.GetRequiredService<WindowHost>().OnExitAll()));

        Services.GetRequiredService<WindowHost>().Start(ProcessRoles.IsRestore(Environment.GetCommandLineArgs()));

        Services.GetRequiredService<IPlayTimeService>().Start();
        Services.GetRequiredService<IGameWatcher>().Start();
        Services.GetRequiredService<GameExitRefresher>().Start();
        Services.GetRequiredService<ResourceTaskMonitor>().Start(dispatcher);
        RefreshWallpaperOnNewVersion(dispatcher);
        Services.GetRequiredService<AppUpdateCoordinator>().Start(
            Services.GetRequiredService<WindowHost>().Current,
            Environment.GetCommandLineArgs());
    }

    // 官方开放新版本时壁纸也会换期
    private static void RefreshWallpaperOnNewVersion(DispatcherQueue dispatcher)
    {
        var wallpaper = Services.GetRequiredService<WallpaperService>();
        Services.GetRequiredService<OnlineVersionWatcher>().Changed += () =>
            dispatcher.TryEnqueue(() => _ = wallpaper.RefreshAsync());
    }

    private void OnRedirected(object? sender, AppActivationArguments e) =>
        _dispatcher?.TryEnqueue(() => Services.GetRequiredService<WindowHost>().BringToFront());

    private static IServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        services.AddXiyinCore(PlayTimeMode.ReadOnly);
        services.AddSingleton<MainWindow>();
        services.AddSingleton<WindowHost>();
        services.AddSingleton<BackgroundLink>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<WallpaperService>();
        services.AddSingleton<IFolderPicker, FolderPickerService>();
        services.AddSingleton<IImagePicker, ImagePickerService>();
        services.AddSingleton<IGachaFilePicker, GachaFilePickerService>();
        services.AddSingleton<IProgramPicker, ProgramPickerService>();
        services.AddSingleton<ThumbnailService>();
        services.AddSingleton<ResourceTaskMonitor>();
        services.AddSingleton<AppUpdateCoordinator>();
        services.AddTransient<HomeViewModel>();
        services.AddTransient<SettingViewModel>();
        services.AddTransient<PlayTimeViewModel>();
        services.AddTransient<ScreenshotViewModel>();
        // 页面和里面的几个视图共用一份
        services.AddSingleton<AccountInfoViewModel>();
        services.AddSingleton<GachaViewModel>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<SignViewModel>();
        services.AddTransient<TowerViewModel>();
        services.AddTransient<BriefingViewModel>();
        services.AddTransient<ResourceViewModel>();

        return services.BuildServiceProvider();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
}