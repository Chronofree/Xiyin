using Microsoft.Windows.Storage.Pickers;

namespace Xiyin.Services;

public interface IProgramPicker
{
    Task<string?> PickProgramAsync();
}

public sealed class ProgramPickerService(WindowHost host) : IProgramPicker
{
    public async Task<string?> PickProgramAsync()
    {
        if (host.Current is not { } window)
        {
            return null;
        }

        var picker = new FileOpenPicker(window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.ComputerFolder,
            ViewMode = PickerViewMode.List,
        };
        picker.FileTypeFilter.Add(".exe");

        var result = await picker.PickSingleFileAsync();
        return result?.Path;
    }
}