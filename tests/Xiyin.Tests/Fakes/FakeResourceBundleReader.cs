using Xiyin.Core.Game;

namespace Xiyin.Tests.Fakes;

public sealed class FakeResourceBundleReader(params ResourceBundle[] bundles) : IResourceBundleReader
{
    public IReadOnlyList<ResourceBundle> Read(string gameDirectory) => bundles;
}