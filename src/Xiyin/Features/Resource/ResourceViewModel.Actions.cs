using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;

namespace Xiyin.Features.Resource;

// 资源管理页的操作：检查更新、开始和暂停任务、选择目录
public sealed partial class ResourceViewModel
{
    [RelayCommand(CanExecute = nameof(CanRunPrimary))]
    private async Task PrimaryAsync()
    {
        var check = checks.Last;
        switch (_action)
        {
            case ResourcePrimaryAction.Check:
                await CheckAsync();
                break;

            case ResourcePrimaryAction.Update:
                await StartWithModeAsync(ResourceOperation.Update, check);
                break;

            case ResourcePrimaryAction.Predownload:
                await StartWithModeAsync(ResourceOperation.Predownload, check);
                break;

            case ResourcePrimaryAction.Pause:
                await monitor.PauseAsync();
                break;

            case ResourcePrimaryAction.Resume:
                RefreshEnvironment();
                await monitor.ResumeAsync();
                break;
        }
    }

    [RelayCommand]
    private async Task PauseOrResumeAsync()
    {
        if (monitor.Current?.Status == ResourceTaskStatus.Running)
        {
            await monitor.PauseAsync();
        }
        else
        {
            RefreshEnvironment();
            await monitor.ResumeAsync();
        }
    }

    // 取消任务的确认框里的说明
    public async Task<string> CancelNoteAsync()
    {
        if (monitor.Current is not { } task)
        {
            return "";
        }

        var files = await Task.Run(() => staged.Find(task.Operation, task.TargetVersion));
        return ResourceText.CancelNote(files, ResourceText.DownloadedBytes(task));
    }

    // 页面确认后调用
    public Task CancelTaskAsync() => monitor.CancelAndDiscardAsync();

    // 取消后继续下载：模式已记在临时目录里，不用再选
    [RelayCommand(CanExecute = nameof(CanContinueDiscarded))]
    private Task ContinueDiscardedAsync() =>
        _discard is { } pending ? StartAsync(pending.Operation, pending.TargetVersion) : Task.CompletedTask;

    [RelayCommand]
    private Task DeleteDiscardedAsync() => monitor.DeleteDiscardedAsync();

    [RelayCommand(CanExecute = nameof(CanRepair))]
    private Task RepairAsync() => StartAsync(ResourceOperation.Repair, null);

    // 对话框用
    public GameInstallInfo? CurrentInstall => installs.Get();

    public string? GameDirectoryPath => locator.Locate();

    public async Task AfterUninstallAsync(UninstallResult result)
    {
        _localResult = UninstallText.Finished(result);
        RefreshEnvironment();
        await CheckAsync();
    }

    public Task AfterBundlesChangedAsync()
    {
        RefreshEnvironment();
        return CheckAsync();
    }

    [RelayCommand]
    private async Task ChooseInstalledGameAsync()
    {
        if (await folderPicker.PickFolderAsync() is not { } selected)
        {
            return;
        }

        var directory = locator.SetFromUserSelection(selected);
        _localResult = directory is null ? LaunchMessages.DirectoryInvalid() : LaunchMessages.DirectoryFound(directory);
        if (directory is not null)
        {
            await Task.Run(installs.Reimport);
        }

        RefreshEnvironment();
        await CheckAsync();
    }

    [RelayCommand]
    private void OpenGameDirectory()
    {
        if (locator.Locate() is { } directory)
        {
            Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true })?.Dispose();
        }
    }

    [RelayCommand]
    private async Task ReimportGameInfoAsync()
    {
        await Task.Run(installs.Reimport);
        await CheckAsync();
    }

    private async Task StartAsync(ResourceOperation operation, string? target)
    {
        RefreshEnvironment();
        if (!await monitor.StartAsync(operation, target))
        {
            ShowBanner(InfoBarSeverity.Warning, "未能开始任务", "已有任务正在进行，或后台进程未响应。");
        }
    }

    // 大版本更新先选模式；在选择框里取消就不开始
    private async Task StartWithModeAsync(ResourceOperation operation, ResourceCheckResult? check)
    {
        if (!ResourceSpace.AsksMode(operation, check, _staging) || check is not { TargetVersion: { } target } || ChooseMode is not { } choose)
        {
            await StartAsync(operation, check?.TargetVersion);
            return;
        }

        RefreshEnvironment();
        if (await choose(operation, check, _freeBytes) is not { } mode)
        {
            return;
        }

        if (!await monitor.StartAsync(operation, target, mode))
        {
            ShowBanner(InfoBarSeverity.Warning, "未能开始任务", "已有任务正在进行，或后台进程未响应。");
        }
    }

    // 在别处更新过游戏，或距上次检查超过 10 分钟
    private async Task CheckIfNeededAsync()
    {
        if (await Task.Run(installs.Sync) || checks.NeedsCheck(ResourceCheckService.PageInterval))
        {
            await CheckAsync();
        }
    }

    private async Task CheckAsync()
    {
        _checking = true;
        Refresh();
        try
        {
            await Task.Run(() => checks.CheckAsync());
        }
        catch (Exception)
        {
            // 失败结果由检查服务记录
        }
        finally
        {
            _checking = false;
        }

        if (_dispatcher is not null)
        {
            RefreshEnvironment();
            Refresh();
        }
    }
}
