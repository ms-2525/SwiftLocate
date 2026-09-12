using System.IO;
using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// "Start on login" = exactly one shortcut (<c>SwiftLocate.lnk</c>) in the
/// user's Startup folder. The shortcut FILE is the single source of truth:
/// it exists → both the tray tick and the lens-menu ON pill are on.
/// Nothing is mirrored into settings.json, so if the user hand-deletes the
/// file via <c>shell:startup</c>, both menus self-correct the next time
/// they open.
/// <para/>
/// Shortcut creation uses the WScript.Shell COM object (same mechanism
/// Explorer's own "Create shortcut" uses). The target is
/// <see cref="Environment.ProcessPath"/>, which stays correct even if
/// <c>Assembly.Location</c> is empty (the IL3000 single-file trap — this
/// app bans single-file, but ProcessPath is still the right owner).
/// Working directory is the exe folder so a login launch still finds
/// <c>Everything64.dll</c> next to the binary (ONE EXE RULE).
/// </summary>
public static class StartupShortcutService
{
    public const string ShortcutFileName = "SwiftLocate.lnk";

    /// <summary>%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup</summary>
    private static string StartupFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    public static string ShortcutPath => Path.Combine(StartupFolder, ShortcutFileName);

    /// <summary>True when the startup shortcut exists (= "Start on login" is on).</summary>
    public static bool IsEnabled => File.Exists(ShortcutPath);

    /// <summary>Tick on → remove the shortcut; tick off → create it.</summary>
    public static bool Toggle() => IsEnabled ? Disable() : Enable();

    public static bool Enable() => Enable(StartupFolder, Environment.ProcessPath);

    public static bool Disable() => Disable(StartupFolder);

    /// <summary>
    /// Write (or rewrite) the one <c>SwiftLocate.lnk</c>. Re-calling while
    /// enabled is still one file — the filename is the duplicate guard.
    /// Rewrite is intentional: a Debug/Release/publish switch must retarget
    /// the shortcut at THIS exe, otherwise login would start a stale copy.
    /// </summary>
    public static bool Enable(string? startupFolder, string? exePath)
    {
        if (string.IsNullOrWhiteSpace(startupFolder) || string.IsNullOrWhiteSpace(exePath))
            return false;

        try
        {
            Directory.CreateDirectory(startupFolder);
            string lnkPath = Path.Combine(startupFolder, ShortcutFileName);

            if (!File.Exists(exePath))
                return false; // target vanished; refuse to write a dead shortcut

            if (!TryWriteShortcut(lnkPath, exePath))
                return false;

            return File.Exists(lnkPath);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("startup-shortcut", AppLogger.ErrorCategory(ex));
            return false;
        }
    }

    /// <summary>
    /// Remove the shortcut. Removing one that is already gone counts as
    /// success (the goal is "not installed", not "delete something").
    /// </summary>
    public static bool Disable(string? startupFolder)
    {
        if (string.IsNullOrWhiteSpace(startupFolder))
            return false;

        try
        {
            string lnkPath = Path.Combine(startupFolder, ShortcutFileName);
            if (!File.Exists(lnkPath))
                return true;

            File.Delete(lnkPath);
            return !File.Exists(lnkPath);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("startup-shortcut", AppLogger.ErrorCategory(ex));
            return false;
        }
    }

    private static bool TryWriteShortcut(string lnkPath, string exePath)
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
            return false;

        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            if (shell is null)
                return false;

            // dynamic is the proven WScript.Shell path (same COM object
            // Explorer's "Create shortcut" uses). InvokeMember on the RCW
            // type does not dispatch IDispatch properties reliably.
            dynamic dyn = shell;
            shortcut = dyn.CreateShortcut(lnkPath);
            if (shortcut is null)
                return false;

            dyn = shortcut;
            dyn.TargetPath = exePath;
            dyn.WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty;
            dyn.Description = "SwiftLocate — type-to-search in File Explorer";
            dyn.WindowStyle = 1; // normal; this app has no main window to flash
            dyn.Save();
            return true;
        }
        finally
        {
            ReleaseCom(shortcut);
            ReleaseCom(shell);
        }
    }

    private static void ReleaseCom(object? com)
    {
        if (com is null)
            return;
        try { Marshal.FinalReleaseComObject(com); } catch { }
    }
}
