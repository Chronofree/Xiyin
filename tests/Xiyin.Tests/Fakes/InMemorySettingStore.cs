using Xiyin.Core.Storage;

namespace Xiyin.Tests.Fakes;

public sealed class InMemorySettingStore : ISettingStore
{
    private readonly Dictionary<string, string> _values = [];

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public void Set(string key, string value) => _values[key] = value;
}