using System;
using System.IO;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The one root for live Everything fixtures. <c>%TEMP%</c> is deliberately
/// not used: a machine may exclude it from the Everything index (this one
/// does — its Temp folder had 3.3M junk objects from other tools), and a live
/// test must prove the engine, not the machine's index exclusions. The root
/// lives under LocalAppData, which the index keeps, and every fixture deletes
/// itself plus this root when it was the last one.
/// </summary>
internal static class LiveIndexRoot
{
    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SwiftLocateLiveTests");

    /// <summary>A unique fixture folder under the one shared root.</summary>
    public static string Create(string prefix) =>
        Path.Combine(Root, prefix + "-" + Guid.NewGuid().ToString("N"));

    /// <summary>Removes the shared root once no fixture is left. Never throws.</summary>
    public static void TryRemoveSharedRoot()
    {
        try
        {
            if (Directory.Exists(Root) && Directory.GetFileSystemEntries(Root).Length == 0)
                Directory.Delete(Root);
        }
        catch
        {
        }
    }
}
