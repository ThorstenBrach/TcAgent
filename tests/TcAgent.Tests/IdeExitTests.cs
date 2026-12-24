// The exit codes of the IDE process (TcAgent-internal#480).
using Xunit;

namespace TcAgent.Tests;

public class IdeExitTests
{
    [Theory]
    [InlineData(0L, false)]
    [InlineData(1L, false)]
    [InlineData(255L, true)]
    [InlineData(0xC0000005L, true)]
    public void ExitCodes(long code, bool crash) => Assert.Equal(crash, IdeExit.Meaning(code).Crash);
}
