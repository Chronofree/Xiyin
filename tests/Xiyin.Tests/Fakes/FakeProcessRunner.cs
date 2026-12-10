using Xiyin.Core.Game;

namespace Xiyin.Tests.Fakes;

public sealed class FakeProcessRunner(Exception? throwOnStart = null) : IProcessRunner
{
    public (string FileName, string Arguments, string WorkingDirectory)? LastStart { get; private set; }

    public void Start(string fileName, string arguments, string workingDirectory)
    {
        if (throwOnStart is not null)
        {
            throw throwOnStart;
        }

        LastStart = (fileName, arguments, workingDirectory);
    }
}