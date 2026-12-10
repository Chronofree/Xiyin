using Microsoft.Windows.Storage.Pickers;
using Xiyin.Core.Wallpaper;

namespace Xiyin.Services;

public interface IImagePicker
{
    Task<string?> PickWallpaperFileAsync();
}

/// <summary>壁纸文件选择对话框</summary>
public sealed class ImagePickerService(WindowHost host) : IImagePicker
{
    public async Task<string?> PickWallpaperFileAsync()
    {
        if (host.Current is not { } window)
        {
            return null;
        }

        var picker = new FileOpenPicker(window.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
            ViewMode = PickerViewMode.Thumbnail,
        };

        // 支持的图片和视频格式
        foreach (var extension in WallpaperFormats.ImageExtensions.Concat(WallpaperFormats.VideoExtensions))
        {
            picker.FileTypeFilter.Add(extension);
        }

        var result = await picker.PickSingleFileAsync();
        return result?.Path;
    }
}