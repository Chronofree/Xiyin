using Microsoft.Extensions.DependencyInjection;
using Xiyin.Core.Activity;
using Xiyin.Core.AppUpdate;
using Xiyin.Core.Community;
using Xiyin.Core.Gacha;
using Xiyin.Core.Game;
using Xiyin.Core.Home;
using Xiyin.Core.Lifecycle;
using Xiyin.Core.Net;
using Xiyin.Core.PlayTime;
using Xiyin.Core.Redeem;
using Xiyin.Core.Resource;
using Xiyin.Core.Screenshot;
using Xiyin.Core.Storage;
using Xiyin.Core.Theming;
using Xiyin.Core.Todo;
using Xiyin.Core.Wallpaper;
using Xiyin.Core.Windowing;
using System.Net;

namespace Xiyin.Core;

public static class ServiceCollectionExtensions
{
    // playTimeMode：后台进程用 Record（写数据库），界面进程用 ReadOnly
    public static IServiceCollection AddXiyinCore(
        this IServiceCollection services,
        PlayTimeMode playTimeMode = PlayTimeMode.Record)
    {
        services.AddSingleton(_ => DataPaths.CreateDefault());
        services.AddSingleton(sp => new LifecycleNames(sp.GetRequiredService<DataPaths>().DataDirectory));
        services.AddSingleton<IDatabaseBackup>(sp => new DatabaseBackup(
            sp.GetRequiredService<DataPaths>().DatabasePath,
            sp.GetRequiredService<DataPaths>().DatabaseBackupDirectory,
            sp.GetRequiredService<LifecycleNames>().DatabaseBackup,
            GachaTransfer.EntryVersion(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IDatabaseRecovery>(sp => new DatabaseRecovery(
            sp.GetRequiredService<DataPaths>().DatabasePath,
            sp.GetRequiredService<IDatabaseBackup>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp =>
        {
            // 打开时可能会改表结构，更新后要先备份
            sp.GetRequiredService<IDatabaseBackup>().RunBeforeOpen();
            return new XiyinDatabase(sp.GetRequiredService<DataPaths>().DatabasePath);
        });
        services.AddSingleton<ICacheCleaner>(sp => new CacheCleaner(sp.GetRequiredService<DataPaths>()));
        services.AddSingleton<ICacheAutoCleaner, CacheAutoCleaner>();
        services.AddSingleton<ISettingStore, SqliteSettingStore>();
        services.AddSingleton<IUninstallRegistry, WindowsUninstallRegistry>();
        services.AddSingleton<IGameProcessMonitor, GameProcessMonitor>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IGameWatcher, GameWatcher>();
        services.AddSingleton<IPlayTimeStore, SqlitePlayTimeStore>();
        services.AddSingleton<IPlayTimeService>(sp => new PlayTimeService(
            sp.GetRequiredService<IPlayTimeStore>(),
            sp.GetRequiredService<IGameWatcher>(),
            sp.GetRequiredService<TimeProvider>(),
            playTimeMode));
        services.AddSingleton<IGameLocator, GameLocator>();
        services.AddSingleton<IProcessRunner, ShellProcessRunner>();
        services.AddSingleton<IResourceBundleReader, ResourceBundleReader>();
        services.AddSingleton<IGameInstallStore, GameInstallStore>();
        services.AddSingleton<IGameLauncher, GameLauncher>();
        services.AddSingleton<IScreenshotScanner, ScreenshotScanner>();
        services.AddSingleton<IGachaLogReader, GachaLogReader>();
        services.AddSingleton<IGachaApi, GachaApi>();
        services.AddSingleton<IGachaRecordStore, SqliteGachaRecordStore>();
        services.AddSingleton<IGachaSyncService, GachaSyncService>();
        services.AddSingleton<IGachaCatalogProvider>(sp => new GachaCatalogProvider(sp.GetRequiredService<DataPaths>()));
        services.AddSingleton<IGachaSettings, GachaSettings>();
        services.AddSingleton<IGachaUpdater, GachaUpdater>();
        services.AddSingleton<IGachaLinkChecker, GachaLinkChecker>();
        services.AddSingleton<IGachaIconSource>(sp => new GachaIconSource(
            sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<DataPaths>().GachaIconIndexPath,
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IGachaTransfer>(sp => new GachaTransfer(
            sp.GetRequiredService<IGachaRecordStore>(),
            sp.GetRequiredService<ISettingStore>(),
            sp.GetRequiredService<IGachaCatalogProvider>(),
            sp.GetRequiredService<TimeProvider>(),
            GachaTransfer.EntryVersion()));
        services.AddSingleton<IGachaSheetImporter>(sp => new GachaSheetImporter(
            sp.GetRequiredService<IGachaRecordStore>(),
            sp.GetRequiredService<IGachaCatalogProvider>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ICredentialProtector, DpapiCredentialProtector>();
        services.AddSingleton<ICommunityAccountStore, SqliteCommunityAccountStore>();
        services.AddSingleton<ICommunityApi, CommunityApi>();
        services.AddSingleton<AccessTokenCache>();
        services.AddSingleton<AccessTokenProvider>();
        services.AddSingleton<ISnapshotStore, SqliteSnapshotStore>();
        services.AddSingleton<ICommunityDataService, CommunityDataService>();
        services.AddSingleton<ICommunityViewSettings, CommunityViewSettings>();
        services.AddSingleton<IGameDataRefresher, GameDataRefresher>();
        services.AddSingleton<GameExitRefresher>();
        services.AddSingleton<CommunitySignOut>();
        services.AddSingleton<ICommunityLogin, CommunityLogin>();
        services.AddSingleton(sp => new CommunityImageCache(
            sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<DataPaths>().CommunityImageDirectory,
            time: sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISignRecordStore, SqliteSignRecordStore>();
        services.AddSingleton<ISignSettings, SignSettings>();
        services.AddSingleton<ICommunitySignService, CommunitySignService>();
        services.AddSingleton<ITowerRecordStore, SqliteTowerRecordStore>();
        services.AddSingleton<ITowerService, TowerService>();
        services.AddSingleton<IActivityService>(sp => new ActivityService(
            sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<DataPaths>().ActivityCachePath,
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IRedeemApi, RedeemApi>();
        services.AddSingleton<IRedeemService>(sp => new RedeemService(
            sp.GetRequiredService<IRedeemApi>(),
            sp.GetRequiredService<IActivityService>(),
            sp.GetRequiredService<ICommunityAccountStore>(),
            sp.GetRequiredService<ISettingStore>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ITodoSettings, TodoSettings>();
        services.AddSingleton<ITodoSource, WeeklyTodoSource>();
        services.AddSingleton<ITodoSource, TowerTodoSource>();
        services.AddSingleton<ITodoSource, ActivityTodoSource>();
        services.AddSingleton<ITodoSource, GachaTodoSource>();
        services.AddSingleton<ITodoService, TodoService>();
        services.AddTransient<IHomeNotices, HomeNotices>();
        services.AddSingleton<IBriefingRecordStore, SqliteBriefingRecordStore>();
        services.AddSingleton<IBriefingService, BriefingService>();
        services.AddSingleton<SignCoordinator>();
        services.AddSingleton<IHomeSettings, HomeSettings>();
        services.AddSingleton<IAppearanceSettings, AppearanceSettings>();
        services.AddSingleton<IWindowSettings, WindowSettings>();
        services.AddSingleton<AppLifetime>();
        // 网络请求共用一个 HttpClient（反复新建会耗尽连接）；20 秒超时；
        // 服务器声明了压缩（Content-Encoding: gzip 等）时自动解压；多个地址错开并行地连
        services.AddSingleton(_ => new HttpClient(new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectCallback = FastConnector.Shared.ConnectAsync,
        })
        {
            Timeout = TimeSpan.FromSeconds(20),
        });
        services.AddSingleton<IWallpaperSettings, WallpaperSettings>();
        services.AddSingleton<IOfficialWallpaperSource, OfficialWallpaperSource>();
        services.AddSingleton<IResourceIndexSource, ResourceIndexSource>();
        services.AddSingleton<IResourceCheckService, ResourceCheckService>();
        services.AddSingleton<OnlineVersionWatcher>();
        services.AddSingleton<IResourceManifestSource, ResourceManifestSource>();
        services.AddSingleton<IResourceSettings, ResourceSettings>();
        services.AddSingleton(sp =>
        {
            var resourceSettings = sp.GetRequiredService<IResourceSettings>();
            var throttle = new DownloadThrottle(sp.GetRequiredService<TimeProvider>())
            {
                Limit = resourceSettings.GetSpeedLimit() ?? 0,
            };
            resourceSettings.SpeedLimitChanged += limit => throttle.Limit = limit ?? 0;
            return throttle;
        });
        services.AddSingleton(sp => new FileDownloader(
            FileDownloader.CreateHttpClient(), throttle: sp.GetRequiredService<DownloadThrottle>()));
        services.AddSingleton<IResourceTaskRunner, ResourceTaskRunner>();
        services.AddSingleton<PausedTaskStore>();
        services.AddSingleton<PredownloadAutoPause>();
        services.AddSingleton<PendingDiscardStore>();
        services.AddSingleton<StagedDownloads>();
        services.AddSingleton<DownloadDiscarder>();
        services.AddSingleton<IAppReleaseSource>(sp => new GitHubReleaseSource(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton<IAppUpdateService>(sp => new AppUpdateService(
            sp.GetRequiredService<IAppReleaseSource>(),
            sp.GetRequiredService<ISettingStore>(),
            sp.GetRequiredService<TimeProvider>(),
            AppVersions.Parse(GachaTransfer.EntryVersion()) ?? new Version(0, 0, 0)));
        services.AddSingleton(_ => new AppPackageDownloader(FileDownloader.CreateHttpClient()));
        services.AddSingleton<IOfficialLauncherMonitor, OfficialLauncherMonitor>();
        services.AddSingleton<IResourceRepairService, ResourceRepairService>();
        services.AddSingleton<IPatchApplier, SharpPatchApplier>();
        services.AddSingleton<IResourceModeRequests, ResourceModeRequests>();
        services.AddSingleton<IResourceUpdateService, ResourceUpdateService>();
        services.AddSingleton<IGameInstallRequests, GameInstallRequests>();
        services.AddSingleton<IGameInstallService, GameInstallService>();
        services.AddSingleton<ResourceJobFactory>();
        services.AddSingleton<GameUninstallService>();
        services.AddSingleton<BundleRemover>();

        // 后台进程用 ResourceTaskServer 执行任务，界面进程用 IResourceTaskClient 发指令
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<IResourceSettings>();
            var throttle = sp.GetRequiredService<DownloadThrottle>();
            return new ResourceTaskServer(
                sp.GetRequiredService<LifecycleNames>().ResourcePipe,
                sp.GetRequiredService<IResourceTaskRunner>(),
                sp.GetRequiredService<DownloadDiscarder>(),
                sp.GetRequiredService<ResourceJobFactory>().Create,
                () => throttle.Limit = settings.GetSpeedLimit() ?? 0,
                sp.GetRequiredService<TimeProvider>());
        });
        services.AddSingleton<IResourceTaskClient>(sp => new ResourceTaskClient(
            sp.GetRequiredService<LifecycleNames>().ResourcePipe,
            sp.GetRequiredService<IResourceSettings>()));
        services.AddSingleton(sp =>
        {
            var client = sp.GetRequiredService<IResourceTaskClient>();
            return new ResourceCheckRetry(sp.GetRequiredService<IResourceCheckService>(), () => client.Current is not null);
        });
        services.AddSingleton(sp => new WallpaperCache(
            sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<DataPaths>().WallpaperCacheDirectory));
        return services;
    }
}