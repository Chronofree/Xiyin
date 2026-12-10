using System.Security.Cryptography;
using System.Text.Json;

namespace Xiyin.Core.Community;

public sealed record CommunityCredential(string Token, string DeviceId)
{
    public override string ToString() => "CommunityCredential(***)";
}

public interface ICredentialProtector
{
    byte[] Protect(CommunityCredential credential);

    // 解不开时返回 null
    CommunityCredential? Unprotect(byte[] data);
}

// 按当前 Windows 用户加密
public sealed class DpapiCredentialProtector : ICredentialProtector
{
    private static readonly byte[] Entropy = "Xiyin.Community.v1"u8.ToArray();

    public byte[] Protect(CommunityCredential credential) =>
        ProtectedData.Protect(CredentialFormat.Write(credential), Entropy, DataProtectionScope.CurrentUser);

    public CommunityCredential? Unprotect(byte[] data)
    {
        try
        {
            return CredentialFormat.Read(ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

public static class CredentialFormat
{
    public static byte[] Write(CommunityCredential credential)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("token", credential.Token);
            writer.WriteString("deviceId", credential.DeviceId);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    public static CommunityCredential? Read(byte[] data)
    {
        try
        {
            using var document = JsonDocument.Parse(data);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("token", out var token) && token.ValueKind == JsonValueKind.String
                && root.TryGetProperty("deviceId", out var device) && device.ValueKind == JsonValueKind.String
                && !string.IsNullOrEmpty(token.GetString()))
            {
                return new CommunityCredential(token.GetString()!, device.GetString() ?? "");
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }
}
