using Xiyin.Core.Game;

namespace Xiyin.Tests.Fakes;

public sealed class FakeGameLocator(string? directory) : IGameLocator
{
    public string? Directory { get; set; } = directory;

    public string? Locate() => Directory;

    public string? SetFromUserSelection(string selectedDirectory) => null;
}