using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourceErrorsTests
{
    private static IOException IoError(uint hresult) => new("x", unchecked((int)hresult));

    [Fact]
    public void 按异常种类分出错误()
    {
        Assert.Equal(ResourceError.Network, ResourceErrors.Classify(new HttpRequestException("x")));
        Assert.Equal(ResourceError.Network, ResourceErrors.Classify(new TimeoutException()));
        Assert.Equal(ResourceError.Network, ResourceErrors.Classify(new TaskCanceledException()));
        Assert.Equal(ResourceError.VerifyFailed, ResourceErrors.Classify(new ResourceVerifyException("x")));
        Assert.Equal(ResourceError.DiskFull, ResourceErrors.Classify(IoError(0x80070070)));
        Assert.Equal(ResourceError.DiskFull, ResourceErrors.Classify(IoError(0x80070027)));
        Assert.Equal(ResourceError.FileInUse, ResourceErrors.Classify(IoError(0x80070020)));
        Assert.Equal(ResourceError.FileInUse, ResourceErrors.Classify(new UnauthorizedAccessException()));
        Assert.Equal(ResourceError.Unknown, ResourceErrors.Classify(IoError(0x80070005)));
        Assert.Equal(ResourceError.Unknown, ResourceErrors.Classify(new InvalidOperationException()));
        Assert.Equal(ResourceError.PatchFailed, ResourceErrors.Classify(new ResourceTaskException(ResourceError.PatchFailed, "a")));
    }

    [Fact]
    public void 只有网络和核对出错才重试()
    {
        Assert.True(ResourceErrors.IsRetryable(new HttpRequestException("x")));
        Assert.True(ResourceErrors.IsRetryable(new ResourceVerifyException("x")));
        Assert.False(ResourceErrors.IsRetryable(IoError(0x80070070)));
        Assert.False(ResourceErrors.IsRetryable(IoError(0x80070020)));
    }
}
