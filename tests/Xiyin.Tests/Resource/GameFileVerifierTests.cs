using System.Security.Cryptography;
using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class GameFileVerifierTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly byte[] _data = new byte[3000];
    private readonly ResourceFile _whole;
    private readonly ResourceFile _chunked;

    public GameFileVerifierTests()
    {
        Directory.CreateDirectory(_root);
        new Random(7).NextBytes(_data);
        _whole = new ResourceFile("a.bin", Md5(_data), _data.Length, []);
        _chunked = new ResourceFile(
            "a.bin",
            Md5(_data),
            _data.Length,
            [
                new FileChunk(0, 999, Md5(_data[..1000])),
                new FileChunk(1000, 1999, Md5(_data[1000..2000])),
                new FileChunk(2000, 2999, Md5(_data[2000..])),
            ]);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string PathOf => Path.Combine(_root, "a.bin");

    private static string Md5(byte[] data) => Convert.ToHexStringLower(MD5.HashData(data));

    private TransferProgress Progress() => new(_data.Length, TimeProvider.System);

    [Fact]
    public async Task 内容一致_通过()
    {
        File.WriteAllBytes(PathOf, _data);

        Assert.True(await GameFileVerifier.IsIntactAsync(_whole, PathOf, Progress(), default));
        Assert.True(await GameFileVerifier.IsIntactAsync(_chunked, PathOf, Progress(), default));
    }

    [Fact]
    public async Task 缺失或大小不对_不通过_进度记满()
    {
        var progress = Progress();
        Assert.False(await GameFileVerifier.IsIntactAsync(_whole, PathOf, progress, default));
        Assert.Equal(_data.Length, progress.DoneBytes);

        File.WriteAllBytes(PathOf, _data[..2999]);
        Assert.False(await GameFileVerifier.IsIntactAsync(_whole, PathOf, Progress(), default));
    }

    [Fact]
    public async Task 内容坏了_不通过()
    {
        var damaged = (byte[])_data.Clone();
        damaged[2500] ^= 0xFF;
        File.WriteAllBytes(PathOf, damaged);

        Assert.False(await GameFileVerifier.IsIntactAsync(_whole, PathOf, Progress(), default));
    }

    [Fact]
    public async Task 分块文件_坏块之后不再读_进度记满()
    {
        var damaged = (byte[])_data.Clone();
        damaged[500] ^= 0xFF;
        File.WriteAllBytes(PathOf, damaged);
        var progress = Progress();

        Assert.False(await GameFileVerifier.IsIntactAsync(_chunked, PathOf, progress, default));
        Assert.Equal(_data.Length, progress.DoneBytes);
    }

    [Fact]
    public async Task 文件被其他程序打开_也能核对()
    {
        File.WriteAllBytes(PathOf, _data);
        await using var other = new FileStream(PathOf, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.True(await GameFileVerifier.IsIntactAsync(_whole, PathOf, Progress(), default));
    }
}
