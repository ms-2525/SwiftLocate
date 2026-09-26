using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Address-band text becomes a folder only when it is a real path or one
/// known-folder name. Two different answers are empty.
/// </summary>
public sealed class FilePickerFolderTests
{
    private static readonly IReadOnlyDictionary<string, string> Names =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Downloads"] = @"C:\Users\x\Downloads",
            ["Documents"] = @"C:\Users\x\Documents",
        };

    private static bool Exists(string path) =>
        path.Equals(@"C:\Work", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"C:\", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"C:\Users\x\Downloads", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"C:\Users\x\Documents", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"\\server\share", StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData("Address: C:\\Work", @"C:\Work")]
    [InlineData(@"C:\Work\", @"C:\Work")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"Address: \\server\share", @"\\server\share")]
    [InlineData("Address: Downloads", @"C:\Users\x\Downloads")]
    [InlineData("downloads", @"C:\Users\x\Downloads")]
    [InlineData("Address: NotAFolder", "")]
    [InlineData(@"C:\Missing", "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("Address:", "")]
    public void ParseAddressText_KeepsOnlyARealFolder(string text, string expected)
    {
        Assert.Equal(expected, FilePickerFolder.ParseAddressText(text, Names, Exists),
            ignoreCase: true);
    }

    [Fact]
    public void ParseAddressText_Null_IsEmpty()
    {
        Assert.Equal(string.Empty, FilePickerFolder.ParseAddressText(null, Names, Exists));
    }

    [Fact]
    public void ParseAddressText_RootedPath_DoesNotNeedADisplayName()
    {
        Assert.Equal(@"C:\Work", FilePickerFolder.ParseAddressText("Address: C:\\Work", null, Exists),
            ignoreCase: true);
    }

    [Fact]
    public void ParseAddressText_DisplayName_WithoutAMap_IsEmpty()
    {
        Assert.Equal(string.Empty, FilePickerFolder.ParseAddressText("Address: Downloads", null, Exists));
    }

    [Theory]
    [InlineData(@"C:\One", @"C:\Two", "")]
    [InlineData(@"C:\One", @"C:\One", @"C:\One")]
    [InlineData(@"C:\One", "", @"C:\One")]
    [InlineData("", @"C:\Two", @"C:\Two")]
    [InlineData("", "", "")]
    public void Choose_DisagreementIsEmpty(string? shell, string? address, string expected)
    {
        Assert.Equal(expected, FilePickerFolder.Choose(shell, address));
    }

    [Theory]
    [InlineData(@"C:\Parent", @"C:\Parent\Child", @"C:\Parent")]
    [InlineData(@"C:\Parent", "", @"C:\Parent")]
    [InlineData("", @"C:\Parent\Child", @"C:\Parent\Child")]
    [InlineData("", "", "")]
    public void ShownAddress_BreadcrumbWinsWhenTheEditStillNamesTheOldFolder(
        string? breadcrumb, string? edit, string expected)
    {
        Assert.Equal(expected, FilePickerFolder.ChooseShownAddress(breadcrumb, edit));
    }

    [Fact]
    public void Choose_Nulls_AreEmpty()
    {
        Assert.Equal(string.Empty, FilePickerFolder.Choose(null, null));
    }

    [Fact]
    public void IndexDisplayNames_SameLabelOnTwoPaths_IsLeftOut()
    {
        IReadOnlyDictionary<string, string> index = FilePickerFolder.IndexDisplayNames(new[]
        {
            ("Shared", @"C:\A"),
            ("Shared", @"C:\B"),
        });
        Assert.False(index.ContainsKey("Shared"));
    }

    [Fact]
    public void IndexDisplayNames_SamePathTwice_Stays()
    {
        IReadOnlyDictionary<string, string> index = FilePickerFolder.IndexDisplayNames(new[]
        {
            ("Downloads", @"C:\Users\x\Downloads"),
            ("Downloads", @"C:\Users\x\Downloads"),
        });
        Assert.Equal(@"C:\Users\x\Downloads", index["Downloads"]);
    }

    [Fact]
    public void IndexDisplayNames_Null_IsEmpty()
    {
        Assert.Empty(FilePickerFolder.IndexDisplayNames(null));
    }

    [Fact]
    public void NormalizeExisting_Missing_IsEmpty()
    {
        Assert.Equal(string.Empty, FilePickerFolder.NormalizeExisting(
            Path.Combine(Path.GetTempPath(), "ets-missing-" + Guid.NewGuid().ToString("N"))));
    }

    [Fact]
    public void NormalizeExisting_RealFolder_StripsTheTrailingSlash()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ets-norm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Assert.Equal(folder, FilePickerFolder.NormalizeExisting(folder + Path.DirectorySeparatorChar),
                ignoreCase: true);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void ThisComputer_KnownFolderLabel_ParsesBackToThatFolder()
    {
        IReadOnlyDictionary<string, string> names = FilePickerFolder.KnownFolderNames();
        Assert.NotEmpty(names);
        foreach (KeyValuePair<string, string> pair in names)
        {
            Assert.True(Directory.Exists(pair.Value));
            Assert.Equal(pair.Value, FilePickerFolder.ParseAddressText(
                "Address: " + pair.Key, names, Directory.Exists), ignoreCase: true);
        }
    }

    [Fact]
    public void TryRead_ZeroHwnd_IsEmpty_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(string.Empty, FilePickerFolder.TryRead(IntPtr.Zero)));
        Assert.Null(exception);
    }
}
