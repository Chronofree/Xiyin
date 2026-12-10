namespace Xiyin.Core.Game;

public interface IGameLocator
{
    string? Locate();

    string? SetFromUserSelection(string selectedDirectory);
}