namespace Xiyin.Core.Resource;

// 删除临时文件和目录；删不掉（被占用、没权限）就留着，不影响任务
internal static class SafeFile
{
    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public static void ResetFolder(string folder)
    {
        TryDeleteFolder(folder);
        Directory.CreateDirectory(folder);
    }
}
