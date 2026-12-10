using Xiyin.Core.Community;

namespace Xiyin.Tests.Fakes;

public sealed class PlainCredentialProtector : ICredentialProtector
{
    public bool Broken { get; set; }

    public byte[] Protect(CommunityCredential credential) => CredentialFormat.Write(credential);

    public CommunityCredential? Unprotect(byte[] data) => Broken ? null : CredentialFormat.Read(data);
}
