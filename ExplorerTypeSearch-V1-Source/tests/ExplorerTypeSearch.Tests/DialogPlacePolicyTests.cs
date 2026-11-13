using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Every Open/Save Enter choice: file or folder, and the cases that must
/// change nothing (gone window, behind another window, missing target,
/// confirmation box).
/// </summary>
public sealed class DialogPlacePolicyTests
{
    public static IEnumerable<object[]> Cases()
    {
        foreach (FileDialogKind kind in Enum.GetValues<FileDialogKind>())
        foreach (bool folder in new[] { false, true })
        foreach (bool alive in new[] { false, true })
        foreach (bool foreground in new[] { false, true })
        foreach (bool exists in new[] { false, true })
        {
            yield return new object[]
            {
                kind, folder, alive, foreground, exists, Expected(kind, folder, alive, foreground, exists),
            };
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Decide_MatchesTheLockedChoice(
        FileDialogKind kind, bool isFolder, bool alive, bool foreground, bool exists, DialogPlaceKind expected)
    {
        Assert.Equal(expected, DialogPlacePolicy.Decide(kind, isFolder, alive, foreground, exists));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData(@"a\b")]
    [InlineData("a/b")]
    [InlineData("C:name")]
    public void BareName_RejectsAnythingThatIsNotASingleName(string? name)
    {
        Assert.False(DialogPlacePolicy.IsBareFileName(name));
    }

    [Theory]
    [InlineData("alpha-proof.txt")]
    [InlineData("Report")]
    public void BareName_AcceptsASingleFileName(string name)
    {
        Assert.True(DialogPlacePolicy.IsBareFileName(name));
    }

    /// <summary>
    /// The locked grid from docs/File-Dialog-Search-Spec.md §4.4, transcribed
    /// literally. It is deliberately NOT a copy of the policy's branch order:
    /// the three refusals are listed first as one fact ("gone, behind another
    /// window, or a target that no longer exists changes nothing"), then the
    /// two real pickers, then everything else.
    /// </summary>
    private static DialogPlaceKind Expected(
        FileDialogKind kind, bool isFolder, bool alive, bool foreground, bool exists)
    {
        // A dead window, a window that is not in front, or a vanished target
        // never acts, whatever the kind.
        if (!alive || !foreground || !exists)
            return DialogPlaceKind.Refuse;
        return kind switch
        {
            // Only an Open or Save dialog can take a file, and only those two
            // step into a folder.
            FileDialogKind.Open or FileDialogKind.Save =>
                isFolder ? DialogPlaceKind.NavigateFolder : DialogPlaceKind.CommitFile,
            // A folder pick steps into a folder and refuses a file (no file-name box).
            FileDialogKind.FolderPicker when isFolder => DialogPlaceKind.NavigateFolder,
            _ => DialogPlaceKind.Refuse,
        };
    }

    [Fact]
    public void FolderPicker_StepsIntoAFolder_AndRefusesAFile()
    {
        Assert.Equal(
            DialogPlaceKind.NavigateFolder,
            DialogPlacePolicy.Decide(FileDialogKind.FolderPicker, true, true, true, true));
        Assert.Equal(
            DialogPlaceKind.Refuse,
            DialogPlacePolicy.Decide(FileDialogKind.FolderPicker, false, true, true, true));
    }
}
