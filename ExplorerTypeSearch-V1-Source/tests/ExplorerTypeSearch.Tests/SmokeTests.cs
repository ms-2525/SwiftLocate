using Xunit;

namespace ExplorerTypeSearch.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void TestInfrastructureIsAvailable()
    {
        Assert.True(true);
    }

    // Add pure unit tests here as production services are split behind interfaces.
    // Windows integration tests belong in the manual/UI test plan because they
    // require a real Explorer desktop session and Everything.exe.
}
