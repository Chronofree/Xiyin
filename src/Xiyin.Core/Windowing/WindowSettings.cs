using Xiyin.Core.Storage;

namespace Xiyin.Core.Windowing;

public interface IWindowSettings
{
    CloseAction GetCloseAction();

    void SetCloseAction(CloseAction action);

    WindowPlacement? GetPlacement();

    void SetPlacement(WindowPlacement placement);
}

public sealed class WindowSettings(ISettingStore settings) : IWindowSettings
{
    public CloseAction GetCloseAction() =>
        Enum.TryParse<CloseAction>(settings.Get(SettingKeys.WindowCloseAction), out var action)
        && Enum.IsDefined(action)
            ? action
            : CloseAction.Ask;

    public void SetCloseAction(CloseAction action) =>
        settings.Set(SettingKeys.WindowCloseAction, action.ToString());

    public WindowPlacement? GetPlacement() =>
        WindowPlacementText.Parse(settings.Get(SettingKeys.WindowPlacement));

    public void SetPlacement(WindowPlacement placement) =>
        settings.Set(SettingKeys.WindowPlacement, WindowPlacementText.Write(placement));
}