using Microsoft.Windows.Storage.Pickers;

namespace Xiyin.Services;

public interface IGachaFilePicker
{
    Task<string?> PickImportFileAsync();

    Task<string?> PickExportFileAsync(string suggestedFileName);
}

public sealed class GachaFilePickerService(WindowHost host) : IGachaFilePicker
{
    public async Task<string?> PickImportFileAsync()
    {
        if (host.Current is not { } window)
        {
            return null;
        }

        var picker = new FileOpenPicker(window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            ViewMode = PickerViewMode.List,
        };
        picker.FileTypeFilter.Add(".json");

        var result = await picker.PickSingleFileAsync();
        return result?.Path;
    }

    public async Task<string?> PickExportFileAsync(string suggestedFileName)
    {
        if (host.Current is not { } window)
        {
            return null;
        }

        var picker = new FileSavePicker(window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedFileName),
        };
        picker.FileTypeChoices.Add("JSON 文件", new List<string> { ".json" });

        var result = await picker.PickSaveFileAsync();
        return result?.Path;
    }
}