using System.IO;
using System.Runtime.InteropServices;
using Windows.ApplicationModel;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// "Start on login" owner with two backends. Unpackaged (zip/portable/dev):
/// exactly one shortcut (<c>SwiftLocate.lnk</c>) in the user's Startup
/// folder. The shortcut FILE is the single source of truth: it exists →
/// both the tray tick and the lens-menu ON pill are on. Nothing is mirrored
/// into settings.json, so if the user hand-deletes the file via
/// <c>shell:startup</c>, both menus self-correct the next time they open.
/// Packaged (MSIX/Store): the real Startup folder is private to the package,
/// so the official <see cref="StartupTask"/> API drives the manifest's
/// <c>windows.startupTask</c> declaration instead (see
/// <see cref="PackagedTaskId"/>).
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

    /// <summary>
    /// TaskId the MSIX manifest's <c>windows.startupTask</c> extension must
    /// declare (packaging task); the packaged backend reads/writes this one.
    /// </summary>
    public const string PackagedTaskId = "SwiftLocateStartup";

    /// <summary>%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup</summary>
    private static string StartupFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    public static string ShortcutPath => Path.Combine(StartupFolder, ShortcutFileName);

    /// <summary>
    /// True when "Start on login" is on through the active backend: the
    /// packaged StartupTask under MSIX, else the shortcut FILE.
    /// </summary>
    public static bool IsEnabled
    {
        get
        {
            if (PackageIdentity.IsPackaged())
                return PackagedState() == StartupTaskState.Enabled;
            return File.Exists(ShortcutPath);
        }
    }

    /// <summary>Tick on → off; tick off → on, through the active backend.</summary>
    public static bool Toggle()
    {
        if (PackageIdentity.IsPackaged())
            return PackagedToggle();
        return IsEnabled ? Disable() : Enable();
    }

    /// <summary>Turn "Start on login" on through the active backend.</summary>
    public static bool Enable()
    {
        if (PackageIdentity.IsPackaged())
            return PackagedSet(enable: true);
        return Enable(StartupFolder, Environment.ProcessPath);
    }

    /// <summary>Turn "Start on login" off through the active backend.</summary>
    public static bool Disable()
    {
        if (PackageIdentity.IsPackaged())
            return PackagedSet(enable: false);
        return Disable(StartupFolder);
    }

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

    // ---- Packaged (MSIX) backend -------------------------------------
    // A packaged app cannot write the real user Startup folder; Windows
    // provides StartupTask instead. The broker calls are local AppModel
    // operations (milliseconds) awaited inline, exactly like the unpackaged
    // WScript.Shell write below, so the ON/OFF pill always paints from the
    // real state. Everything here is fail-soft: a failure logs and reports
    // OFF; the caller repaints from IsEnabled.

    /// <summary>Current packaged startup state; Disabled on any failure.</summary>
    private static StartupTaskState PackagedState()
    {
        try
        {
            return PackagedTask().State;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("startup-shortcut", AppLogger.ErrorCategory(ex));
            return StartupTaskState.Disabled;
        }
    }

    /// <summary>
    /// Flip the packaged task: a plain Disabled may be enabled (Windows may
    /// still answer DisabledByUser when the user owns it in Task Manager),
    /// a plain Enabled may be disabled; user/policy states stay untouched.
    /// </summary>
    private static bool PackagedToggle()
    {
        try
        {
            var task = PackagedTask();
            if (ShouldDisable(task.State))
                task.Disable();
            else if (ShouldEnable(task.State))
                _ = task.RequestEnableAsync().AsTask().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("startup-shortcut", AppLogger.ErrorCategory(ex));
            return false;
        }
        return PackagedState() == StartupTaskState.Enabled;
    }

    /// <summary>Set the packaged task on/off where the state allows it.</summary>
    private static bool PackagedSet(bool enable)
    {
        try
        {
            var task = PackagedTask();
            if (enable && ShouldEnable(task.State))
                _ = task.RequestEnableAsync().AsTask().GetAwaiter().GetResult();
            else if (!enable && ShouldDisable(task.State))
                task.Disable();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("startup-shortcut", AppLogger.ErrorCategory(ex));
            return false;
        }
        return PackagedState() == StartupTaskState.Enabled;
    }

    /// <summary>Packaged switch mapping: only a plain Disabled can turn on.</summary>
    internal static bool ShouldEnable(StartupTaskState state) =>
        state == StartupTaskState.Disabled;

    /// <summary>Packaged switch mapping: only a plain Enabled can turn off.</summary>
    internal static bool ShouldDisable(StartupTaskState state) =>
        state == StartupTaskState.Enabled;

    private static StartupTask PackagedTask() =>
        StartupTask.GetAsync(PackagedTaskId).AsTask().GetAwaiter().GetResult();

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
