using Microsoft.Windows.Storage.Pickers;

namespace Xiyin.Services;

public interface IGachaFilePicker
{
    // JSON 或表格
    Task<string?> PickImportFileAsync();

    // 补全用的表格
    Task<string?> PickTableFileAsync();

    // JSON 或表格
    Task<string?> PickExportFileAsync(string suggestedFileName);

    // 补全用的模板
    Task<string?> PickTemplateFileAsync(string suggestedFileName);
}

public sealed class GachaFilePickerService(WindowHost host) : IGachaFilePicker
{
    private const string JsonExtension = ".json";
    private const string XlsxExtension = ".xlsx";

    public Task<string?> PickImportFileAsync() => PickOpenFileAsync(JsonExtension, XlsxExtension);

    public Task<string?> PickTableFileAsync() => PickOpenFileAsync(XlsxExtension);

    private async Task<string?> PickOpenFileAsync(params string[] extensions)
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
        foreach (var extension in extensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        var result = await picker.PickSingleFileAsync();
        return result?.Path;
    }

    public Task<string?> PickExportFileAsync(string suggestedFileName) =>
        PickSaveFileAsync(suggestedFileName, ("JSON 文件", JsonExtension), ("Excel 工作簿", XlsxExtension));

    public Task<string?> PickTemplateFileAsync(string suggestedFileName) =>
        PickSaveFileAsync(suggestedFileName, ("Excel 工作簿", XlsxExtension));

    // 默认是第一种类型
    private async Task<string?> PickSaveFileAsync(string suggestedFileName, params (string Name, string Extension)[] types)
    {
        if (host.Current is not { } window)
        {
            return null;
        }

        var picker = new FileSavePicker(window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedFileName),
            DefaultFileExtension = types[0].Extension,
        };
        foreach (var (name, extension) in types)
        {
            picker.FileTypeChoices.Add(name, new List<string> { extension });
        }

        var result = await picker.PickSaveFileAsync();
        return result?.Path;
    }
}