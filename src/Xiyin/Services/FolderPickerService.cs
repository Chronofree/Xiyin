using Microsoft.Windows.Storage.Pickers;

namespace Xiyin.Services;

public interface IFolderPicker
{
    Task<string?> PickFolderAsync();
}

public sealed class FolderPickerService(WindowHost host) : IFolderPicker
{
    public async Task<string?> PickFolderAsync()
    {
        if (host.Current is not { } window)
        {
            return null;
        }

        var picker = new FolderPicker(window.AppWindow.Id);
        var result = await picker.PickSingleFolderAsync();
        return result?.Path;
    }
}