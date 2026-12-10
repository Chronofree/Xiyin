namespace Xiyin.Core.Storage;

/// <summary>Interface for a setting store. </summary>
public interface ISettingStore
{
    string? Get(string key);
    void Set(string key, string value);
}