namespace Xiyin.Core.Resource;

// 按操作创建任务：界面发来的指令和恢复暂停的任务共用
public sealed class ResourceJobFactory(
    IResourceRepairService repair,
    IResourceUpdateService update,
    IGameInstallService install)
{
    public ResourceJob Create(ResourceOperation operation, string? targetVersion) => operation switch
    {
        ResourceOperation.Repair => repair.CreateJob(),
        ResourceOperation.Update => update.CreateUpdateJob(targetVersion),
        ResourceOperation.Predownload => update.CreatePredownloadJob(targetVersion),
        ResourceOperation.Install => install.CreateJob(),
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };
}
