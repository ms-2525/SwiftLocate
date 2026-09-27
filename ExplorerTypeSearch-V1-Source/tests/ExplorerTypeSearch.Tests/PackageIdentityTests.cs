using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the packaged-context probe. The test host is unpackaged, so the app
/// must keep its unpackaged behaviour here; the packaged branch is proven
/// live with the MSIX (never simulated).
/// </summary>
public sealed class PackageIdentityTests
{
    [Fact]
    public void IsPackaged_UnpackagedTestHost_IsFalse()
    {
        Assert.False(PackageIdentity.IsPackaged());
    }

    [Fact]
    public void IsPackaged_Repeated_StableAndNeverThrows()
    {
        var exception = Record.Exception(() =>
        {
            bool first = PackageIdentity.IsPackaged();
            Assert.Equal(first, PackageIdentity.IsPackaged());
            Assert.Equal(first, PackageIdentity.IsPackaged());
        });
        Assert.Null(exception);
    }
}
