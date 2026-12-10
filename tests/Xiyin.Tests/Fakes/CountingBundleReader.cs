using Xiyin.Core.Game;

namespace Xiyin.Tests.Fakes;

public sealed class CountingBundleReader(params ResourceBundle[] bundles) : IResourceBundleReader
{
    public ResourceBundle[] Bundles { get; set; } = bundles;

    public int ReadCount { get; private set; }

    public IReadOnlyList<ResourceBundle> Read(string gameDirectory)
    {
        ReadCount++;
        return Bundles;
    }
}