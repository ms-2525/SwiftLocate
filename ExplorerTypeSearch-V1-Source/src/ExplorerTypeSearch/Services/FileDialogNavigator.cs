using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Windows.Automation;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Navigation boundary for native file dialogs: steers a foreground
/// Open/Save dialog to a folder. Production implementation is
/// <see cref="FileDialogNavigator"/> (pure Win32, no COM apartment needs);
/// tests substitute a recording fake to prove the controller only navigates
/// on return, plus fail-closed facts below that run headless.
/// <para/>
/// Safety contract (load-bearing): a folder change is committed only through
/// the address bar, and only after the dialog is classified as a file picker
/// (title + IDOK caption) and the address edit actually has keyboard focus.
/// A folder change never sends IDOK. One address-bar Enter, never two (a
/// SendMessage+PostMessage pair was two keypresses: the first navigated, the
/// second hit Save). A search Enter on a file writes that exact name into
/// the file-name box and posts one click on Open or Save. A folder steps in
/// and does not press the button. Anything unrecognized fails closed with
/// false. Never throws.
/// <para/>
/// Steering shape (ThioJoe modern path): posted Alt+D at the picker HWND
/// (localized accelerator from explorerframe.dll, fallback D — never
/// global SendKeys) until GUI-thread focus is edit 41477, SETTEXT, then
/// one posted Enter on that edit only, with the default button parked on
/// Cancel for the duration. Filename is never read or written. A 1001
/// Edit is the filename box on modern Save dialogs and is never programmed.
/// <para/>
/// Win32, not UIA, by observed necessity (2026-09-10): UIA's descendant walk
/// structurally omits the dialog's bottom pane (verified live on Win11 26100).
/// </summary>
public interface IFileDialogNavigator
{
    /// <summary>
    /// Navigates <paramref name="dialogHwnd"/> to <paramref name="folder"/>.
    /// True means the address band verified-moved inside a bounded poll (a
    /// blind dispatched Enter lied once — Excel ignored it — so success is
    /// reported only on observed movement). False = unsupported, failed,
    /// unready, unmoved, not a picker, or not foreground. Never throws.
    /// Blocks for bounded waits (readiness + move-confirm): callers must
    /// run this off the UI thread.
    /// </summary>
    bool TryNavigate(IntPtr dialogHwnd, string folder);

    /// <summary>
    /// One-way fingerprint of the dialog's address band (the 1001
    /// ToolbarWindow32 breadcrumb — never the 1001 Edit, which is the
    /// filename box on modern Save dialogs).
    /// Lets the controller verify a dispatched navigation actually moved the
    /// picker (before/after hashes) without ever reading a path into the log.
    /// Returns "none" when the band is missing or unreadable. Never throws.
    /// </summary>
    string ReadAddressFingerprint(IntPtr dialogHwnd);

    /// <summary>
    /// Takes this dialog's one write slot. False when the window is gone or
    /// a write is already in progress. The caller must finish with
    /// <see cref="TryPlaceReserved"/> or <see cref="ReleasePlace"/>.
    /// </summary>
    bool TryReserve(IntPtr dialogHwnd) => false;

    /// <summary>
    /// Places one choice into a dialog whose slot <see cref="TryReserve"/>
    /// already holds, then releases the slot. False changes nothing that
    /// can be avoided. Never throws.
    /// </summary>
    bool TryPlaceReserved(IntPtr dialogHwnd, string fullPath, bool isFolder) => false;

    /// <summary>
    /// Reserves and places on the calling thread. False when the dialog is
    /// gone, not foreground, not a picker, busy, or the choice cannot be
    /// shown. A file posts one click on Open or Save after the name is in
    /// the box. A folder does not press the button. Never throws.
    /// </summary>
    bool TryPlace(IntPtr dialogHwnd, string fullPath, bool isFolder)
    {
        if (!TryReserve(dialogHwnd))
            return false;
        return TryPlaceReserved(dialogHwnd, fullPath, isFolder);
    }

    /// <summary>Drops a slot taken by <see cref="TryReserve"/> without writing.</summary>
    void ReleasePlace(IntPtr dialogHwnd) { }

    /// <summary>
    /// Asks the dialog's file list to show <paramref name="fullPath"/>'s
    /// name. Returns once the request is queued, not once the list has
    /// moved. False when the name is not a single file or folder. Never
    /// presses Open or Save. Never throws. Arrow-key bursts do not queue
    /// here — <see cref="ShellSelectionSync"/> is the one wait, and it
    /// calls <see cref="ApplyHighlight"/> when that wait ends.
    /// </summary>
    bool TryHighlight(IntPtr dialogHwnd, string fullPath) => false;

    /// <summary>
    /// Paints <paramref name="fullPath"/> into the dialog list, then calls
    /// <paramref name="completed"/> once. The shared highlight queue does
    /// not paint the next row until that call, so the row the user stopped
    /// on is the one that stays. <paramref name="superseded"/> turns true
    /// once a newer, different choice waits in that queue: the paint then
    /// abandons its remaining work at the next step instead of burning its
    /// confirm/fallback budget — it never touches the list again after
    /// <paramref name="completed"/> runs, and the queue still starts the
    /// next paint only after that call. <paramref name="completed"/> may
    /// run after this method returns. Never throws.
    /// </summary>
    void ApplyHighlight(IntPtr dialogHwnd, string fullPath, Func<bool> superseded, Action completed)
    {
        try { TryHighlight(dialogHwnd, fullPath); }
        catch { }
        finally
        {
            try { completed(); }
            catch { }
        }
    }

    /// <summary>
    /// Puts the keyboard on the file list without changing which file is
    /// selected. False when the dialog is not in front or has no list.
    /// Never throws.
    /// </summary>
    bool FocusItemsView(IntPtr dialogHwnd) => false;
}

/// <summary>Production <see cref="IFileDialogNavigator"/> over Win32 child
/// windows. Quick Switch is address-bar Enter only. A search Enter places
/// one choice through the same gates. No UIA/COM. Never throws.
/// </summary>
public sealed class FileDialogNavigator : IFileDialogNavigator
{
    // Address-bar expand after Alt+D is async; poll this long then give up.
    // Idle-path only, never the hook.
    internal const int AddressExpandTimeoutMs = 2000;

    // One in-flight steer per HWND: a second Task.Run from a later
    // foreground flicker must not post another Enter (Save As would
    // commit the file). Static so test and prod instances share it.
    private static readonly ConcurrentDictionary<nint, byte> InFlight = new();

    public bool TryReserve(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return false;
            return InFlight.TryAdd((nint)dialogHwnd, 0);
        }
        catch
        {
            return false;
        }
    }

    public void ReleasePlace(IntPtr dialogHwnd)
    {
        try { InFlight.TryRemove((nint)dialogHwnd, out _); }
        catch { }
    }

    public bool TryPlace(IntPtr dialogHwnd, string fullPath, bool isFolder)
    {
        if (!TryReserve(dialogHwnd))
            return false;
        return TryPlaceReserved(dialogHwnd, fullPath, isFolder);
    }

    public bool TryPlaceReserved(IntPtr dialogHwnd, string fullPath, bool isFolder)
    {
        try
        {
            return Place(dialogHwnd, fullPath, isFolder);
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleasePlace(dialogHwnd);
        }
    }

    public bool TryNavigate(IntPtr dialogHwnd, string folder)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return false;
            if (!InFlight.TryAdd((nint)dialogHwnd, 0))
                return false;
            try
            {
                return TryNavigateAddressBar(dialogHwnd, folder, requireForeground: false);
            }
            finally
            {
                InFlight.TryRemove((nint)dialogHwnd, out _);
            }
        }
        catch
        {
            InFlight.TryRemove((nint)dialogHwnd, out _);
            return false;
        }
    }

    /// <summary>
    /// Put the folder in the address band and Enter once, then CONFIRM the
    /// picker actually moved (and is still open) before reporting success.
    /// Does not touch the filename box, so Save dialogs keep their typed
    /// name and IDOK is never sent.
    /// </summary>
    private static bool TryNavigateAddressBar(IntPtr dialogHwnd, string folder, bool requireForeground)
    {
        try
        {
            // Presence gate: no address band means this is not a common-item
            // picker. Must fail before injecting Alt+D (a console window
            // pumps WM_NULL and would otherwise eat the chord; a "Save
            // changes?" box is #32770 with an IDOK Save and no band).
            if (requireForeground && !IsForeground(dialogHwnd))
                return false;
            if (FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "ToolbarWindow32") == IntPtr.Zero
                && FindAddressEdit(dialogHwnd) == IntPtr.Zero)
                return false;
            if (!IsDialogClass(dialogHwnd))
                return false;
            if (ClassifyPicker(dialogHwnd) == FileDialogKind.NotPicker)
                return false;
            if (!WaitForDialogReady(dialogHwnd))
                return false;
            string before = AddressFingerprint(dialogHwnd);

            IntPtr edit = EnsureAddressFocused(dialogHwnd, out AddressChord? chord, preferred: null);
            if (edit == IntPtr.Zero)
                return false;
            if (!SetEditText(dialogHwnd, edit, folder))
                return false;
            WaitForEditShows(dialogHwnd, edit, folder);
            NotifyAddressChanged(dialogHwnd, edit);
            // SETTEXT / CBN_EDITCHANGE can collapse the band or bounce
            // focus back to the filename box. Re-expand before Enter;
            // never send Enter while the filename box is focused. Reuse the
            // chord that won the first expand so a dead Alt+D is never probed
            // twice in one jump.
            edit = EnsureAddressFocused(dialogHwnd, out _, preferred: chord);
            if (edit == IntPtr.Zero)
                return false;
            // Park IDOK on Cancel BEFORE posting Enter, and keep it there
            // until the dialog has processed the key (WaitForAddressMove).
            // Restoring in the same method as PostMessage raced the queue
            // and put Save back as default before Enter landed.
            bool hadDefId = TryReadDefId(dialogHwnd, out int originalDef);
            try
            {
                SetDefId(dialogHwnd, NativeMethods.IDCANCEL);
                if (requireForeground && !IsForeground(dialogHwnd))
                    return false;
                if (!SendAddressEnter(dialogHwnd))
                    return false;
                if (!WaitForAddressMove(dialogHwnd, before, AddressMoveTimeoutMs))
                    return false;
                // A Save that fired would have destroyed the dialog. Fail
                // closed even if the breadcrumb moved first.
                if (!NativeMethods.IsWindow(dialogHwnd))
                    return false;
                // Search Enter leaves the keyboard on the file list so the
                // next letter can search the folder just opened. Quick Switch
                // does not move the keyboard.
                if (requireForeground)
                    FocusItemsViewWhenReady(dialogHwnd);
                // Search placement logs activation, not the Quick Switch steer line.
                if (!requireForeground)
                    AppLogger.DialogSteerKind(dialogHwnd, DialogSteerKinds.AddressBar);
                return true;
            }
            finally
            {
                // Restore only a default id we actually read: re-programming a
                // guessed IDOK after a failed DM_GETDEFID would arm the Save
                // that parking on Cancel exists to prevent.
                if (hadDefId && NativeMethods.IsWindow(dialogHwnd))
                    SetDefId(dialogHwnd, originalDef);
            }
        }
        catch
        {
            return false;
        }
    }

    private static FileDialogKind ClassifyPicker(IntPtr dialogHwnd)
    {
        try
        {
            return FileDialogPickerKind.Classify(
                WindowText(dialogHwnd), DefaultButtonText(dialogHwnd));
        }
        catch
        {
            return FileDialogKind.Unknown;
        }
    }

    private static string DefaultButtonText(IntPtr dialogHwnd)
    {
        IntPtr button = FindChild(dialogHwnd, NativeMethods.IDOK, "Button");
        return button == IntPtr.Zero ? string.Empty : WindowText(button);
    }

    private static string WindowText(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero)
                return string.Empty;
            var sb = new StringBuilder(512);
            return NativeMethods.GetWindowText(hwnd, sb, sb.Capacity) > 0
                ? sb.ToString()
                : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool IsDialogClass(IntPtr hwnd)
    {
        try
        {
            return ExplorerContextClassifier.IsDialogRootClass(ClassOf(hwnd));
        }
        catch
        {
            return false;
        }
    }

    // Dialog-readiness ceiling: how long to wait for a freshly-opened or
    // busy dialog to start pumping messages before programming it. Input
    // sent to a dialog still building its initial view is silently lost
    // (Save test green in isolation, red under suite load; Excel Save As
    // ignoring the Enter the same way). WM_NULL has no side effects; the
    // abort-if-hung flag fails fast on wedged windows instead of burning
    // the whole ceiling. Only reached when steer controls already exist, so
    // bogus/console windows still fail instantly. Pool thread only.
    private const int DialogReadyTimeoutMs = 10000;
    private const int DialogReadyProbeMs = 200;
    private const int DialogReadyPollMs = 150;

    // True once the dialog pumps messages (or immediately when already
    // idle). Never throws; false on timeout / unreadable window.
    private static bool WaitForDialogReady(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero)
                return false;
            var deadline = DateTime.UtcNow.AddMilliseconds(DialogReadyTimeoutMs);
            while (true)
            {
                IntPtr r = NativeMethods.SendMessageTimeout(
                    dialogHwnd, NativeMethods.WM_NULL, IntPtr.Zero, IntPtr.Zero,
                    NativeMethods.SMTO_NORMAL | NativeMethods.SMTO_ABORTIFHUNG,
                    (uint)DialogReadyProbeMs, out _);
                if (r != IntPtr.Zero)
                    return true;
                if (DateTime.UtcNow >= deadline)
                    return false;
                Thread.Sleep(DialogReadyPollMs);
            }
        }
        catch
        {
            return false;
        }
    }

    // The Save-protection gate is dialog-thread focus on 41477, not OS
    // foreground: a posted Enter is dispatched by the dialog's own loop
    // via IsDialogMessage(GetFocus()), even when another app is in front.
    // OS-foreground is the controller's job (skip if the user moved on).
    private static bool DialogStillSafe(IntPtr dialogHwnd) =>
        dialogHwnd != IntPtr.Zero && NativeMethods.IsWindow(dialogHwnd);

    // Long confirmation ceiling: loaded machines (and busy host apps like
    // Excel) navigate seconds after the Enter is processed. The FIRST moments
    // are polled tightly because a normal picker lands in well under a
    // second, and a jump that reports as done 600 ms sooner is felt as
    // instant; the later part backs off so a slow host costs no more than it
    // did before (owner report 2026-11-23: "very very slow").
    private const int AddressMoveTimeoutMs = 8000;
    private const int AddressMoveFastPhaseMs = 800;
    private const int AddressMoveFastPollMs = 40;
    private const int AddressMovePollMs = 150;

    // Bounded confirmation poll for the address band: true as soon as its
    // fingerprint differs from the pre-steer value (and is readable).
    // "none" readings are waited through, not trusted — a closing dialog
    // reads "none" forever and simply times out to false. A destroyed
    // window (Save fired) aborts immediately.
    private static bool WaitForAddressMove(IntPtr dialogHwnd, string before, int timeoutMs)
    {
        try
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            var fastUntil = DateTime.UtcNow.AddMilliseconds(AddressMoveFastPhaseMs);
            while (true)
            {
                if (!NativeMethods.IsWindow(dialogHwnd))
                    return false;
                string now = AddressFingerprint(dialogHwnd);
                if (now != "none" && !string.Equals(now, before, StringComparison.Ordinal))
                    return true;
                if (DateTime.UtcNow >= deadline)
                    return false;
                Thread.Sleep(DateTime.UtcNow < fastUntil ? AddressMoveFastPollMs : AddressMovePollMs);
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Closed vocabulary for <see cref="AppLogger.DialogSteerKind"/>. One
    /// steering path: address-bar Enter.
    /// </summary>
    private static class DialogSteerKinds
    {
        public const string AddressBar = "address";
    }

    /// <summary>
    /// Best-effort edit-changed notification for the address band: tells the
    /// address combo its edit changed so a programmed path is adopted before
    /// the posted Enter is processed, instead of being reverted first.
    /// Carries the live control ID of the band that was actually programmed.
    /// Never throws; result is advisory (callers proceed regardless).
    /// </summary>
    private static void NotifyAddressChanged(IntPtr dialogHwnd, IntPtr editHwnd)
    {
        try
        {
            if (!IsOwnedAddressControl(dialogHwnd, editHwnd))
                return;
            IntPtr combo = NativeMethods.GetParent(editHwnd);
            if (combo == IntPtr.Zero || combo == dialogHwnd)
                return;
            int id = NativeMethods.GetDlgCtrlID(editHwnd);
            IntPtr wParam = (IntPtr)((id & 0xFFFF) | (NativeMethods.CBN_EDITCHANGE << 16));
            NativeMethods.SendMessageTimeout(
                combo, NativeMethods.WM_COMMAND, wParam, editHwnd,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out _);
        }
        catch { }
    }

    private static IntPtr FindAddressEdit(IntPtr dialogHwnd) =>
        FindChild(dialogHwnd, NativeMethods.DialogAddressEditId, "Edit");

    // Only send a chord when the address edit does not already have real
    // keyboard focus. Posting one while focused fights the expanded band;
    // skipping it while the filename box has focus makes Enter hit Save.
    //
    // Ctrl+L is tried FIRST (owner decision 2026-11-23): it is the
    // keyboard-map chord every common-item Explorer window binds, and because
    // it goes out as real input it works even on a host that owns its Alt menu
    // accelerators — measured live on Marqora 1.0.37 (2026-11-23), where
    // posted Alt+D, posted Ctrl+L, keybd_event Alt+D and SendKeys %d all left
    // focus on 1152 for the whole wait while a REAL Ctrl+L expanded the band at
    // once. Alt+D (the localized menu mnemonic, posted at the picker HWND) is
    // the FALLBACK for any picker that does not answer Ctrl+L.
    //
    // Both chords are only trusted once the address edit is BOTH focused and
    // on screen: a collapsed band can hold focus, and an Enter there is
    // answered by the dialog itself (measured live — it closed the picker),
    // so a hidden band must never reach the Enter.
    private static IntPtr EnsureAddressFocused(
        IntPtr dialogHwnd, out AddressChord? used, AddressChord? preferred = null)
    {
        used = null;
        if (!PickerStillSafe(dialogHwnd))
            return IntPtr.Zero;
        if (IsAddressEditShownAndFocused(dialogHwnd))
            return FindAddressEdit(dialogHwnd);
        var deadline = DateTime.UtcNow.AddMilliseconds(AddressExpandTimeoutMs);
        IReadOnlyList<AddressChord> order = AddressChordOrder();
        // Re-expand after SETTEXT: try the chord that ALREADY won this dialog
        // first. On a host whose Alt menu swallows Alt+D the band can collapse
        // when a path is programmed, and without this the re-expand would pay
        // the dead-chord probe slice again on the one path the owner feels
        // most (a jump that already worked once).
        if (preferred is not null && order.Count > 1)
            order = PreferredFirst(order, preferred.Value);
        for (int i = 0; i < order.Count; i++)
        {
            SendAddressBarChord(dialogHwnd, order[i]);
            // The last chord waits out the whole ceiling; an earlier one only
            // gets a short slice, because the next chord does the same job and
            // a picker that answers it does so in milliseconds. This is what
            // keeps a jump quick when the leading chord is ignored: a dead
            // chord never burns the full two seconds before the fallback is
            // tried (jumps took 4-7 s live before this, 2026-11-23).
            DateTime until = i == order.Count - 1
                ? deadline
                : Min(deadline, DateTime.UtcNow.AddMilliseconds(AddressChordProbeMs));
            IntPtr focused = WaitForAddressEditFocused(dialogHwnd, until);
            if (focused != IntPtr.Zero)
            {
                used = order[i];
                return focused;
            }
            if (!PickerStillSafe(dialogHwnd))
                return IntPtr.Zero;
        }
        return IntPtr.Zero;
    }

    private static DateTime Min(DateTime a, DateTime b) => a <= b ? a : b;

    /// <summary>
    /// The chord order with <paramref name="first"/> moved to the front. Pure
    /// so a jump's re-expand order is pinned without a live dialog. Never throws.
    /// </summary>
    internal static IReadOnlyList<AddressChord> PreferredFirst(
        IReadOnlyList<AddressChord> order, AddressChord first)
    {
        var result = new List<AddressChord>(order.Count) { first };
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i] != first)
                result.Add(order[i]);
        }
        return result;
    }

    /// <summary>
    /// How long an earlier chord may take before the next one is tried. A
    /// picker that binds the chord expands the band in tens of milliseconds,
    /// so this is generous for the working case and short enough that the
    /// fallback does not make a jump feel broken. Never user-visible text.
    /// </summary>
    internal const int AddressChordProbeMs = 250;

    /// <summary>
    /// The chords to try, in order. Pure so the fallback order is pinned
    /// without a live dialog. Owner decision 2026-11-23: Ctrl+L first (real
    /// input, works on every host including a WinUI picker that swallows the
    /// Alt menu), then the posted Alt+D mnemonic as the fallback. Never throws.
    /// </summary>
    internal static IReadOnlyList<AddressChord> AddressChordOrder() =>
        new[] { AddressChord.ControlL, AddressChord.Accelerator };

    /// <summary>
    /// True only when the expanded address edit exists, is on screen, and the
    /// dialog thread's focus is inside it — the three facts an Enter needs.
    /// Never throws.
    /// </summary>
    private static bool IsAddressEditShownAndFocused(IntPtr dialogHwnd)
    {
        try
        {
            IntPtr edit = FindAddressEdit(dialogHwnd);
            if (edit == IntPtr.Zero || !NativeMethods.IsWindowVisible(edit))
                return false;
            return IsAddressFocused(dialogHwnd, edit);
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr WaitForAddressEditFocused(IntPtr dialogHwnd, DateTime deadline)
    {
        while (true)
        {
            if (!PickerStillSafe(dialogHwnd))
                return IntPtr.Zero;
            // Focus alone is not enough: a collapsed band can still hold it,
            // and an Enter there is answered by the dialog (it closed a live
            // picker on 2026-11-23). Demand the expanded band on screen too.
            if (IsAddressEditShownAndFocused(dialogHwnd))
                return FindAddressEdit(dialogHwnd);
            if (DateTime.UtcNow >= deadline)
                return IntPtr.Zero;
            Thread.Sleep(15);
        }
    }

    /// <summary>
    /// True when this window has the common-item address band (breadcrumb
    /// toolbar 1001, or the expanded address edit 41477). The same presence
    /// gate <see cref="PickerStillSafe"/> uses before any key. A console
    /// window and a "Save changes?" box do not have it. Never throws.
    /// </summary>
    public static bool HasAddressBand(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return false;
            return FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "ToolbarWindow32") != IntPtr.Zero
                || FindChild(dialogHwnd, NativeMethods.DialogAddressEditId, "Edit") != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Open / Save / Unknown / NotPicker for a live window. Empty and dead
    /// windows are Unknown, never a picker we will type into. Never throws.
    /// </summary>
    public static FileDialogKind ReadKind(IntPtr dialogHwnd)
    {
        if (dialogHwnd == IntPtr.Zero)
            return FileDialogKind.Unknown;
        return ClassifyPicker(dialogHwnd);
    }

    /// <summary>
    /// Cheap last-instant Enter gate: control id + class only (one
    /// GetDlgCtrlID + GetClassName, no waits). True only for the expanded
    /// address band (41477 Edit/Combo). Filename (1148, 1001 Edit) and
    /// IDOK/Save never pass. Public so tests pin the allow-list without a
    /// live dialog.
    /// </summary>
    public static bool AddressBarOwnsFocus(int focusedControlId, string? focusedClass)
    {
        if (focusedControlId != NativeMethods.DialogAddressEditId)
            return false;
        if (string.IsNullOrEmpty(focusedClass))
            return false;
        return focusedClass == "Edit"
            || focusedClass == "ComboBox"
            || focusedClass == "ComboBoxEx32";
    }

    /// <summary>
    /// Cheap denylist for every write (SETTEXT, notify, Enter): filename
    /// box (1148, or 1001 Edit on modern Save) and IDOK/Save. Public so
    /// tests pin it without a live dialog.
    /// </summary>
    public static bool IsUnsafeCommitControl(int controlId, string? className)
    {
        if (controlId == NativeMethods.DialogFileNameControlId)
            return true;
        if (controlId == NativeMethods.DialogAddressBandId
            && string.Equals(className, "Edit", StringComparison.Ordinal))
            return true;
        if (controlId == NativeMethods.IDOK
            && string.Equals(className, "Button", StringComparison.Ordinal))
            return true;
        return false;
    }

    // Child of this dialog + address allow-list + not filename/Save.
    // Used immediately before SETTEXT / notify / Enter.
    private static bool IsOwnedAddressControl(IntPtr dialogHwnd, IntPtr hwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || hwnd == IntPtr.Zero)
                return false;
            if (!NativeMethods.IsWindow(dialogHwnd) || !NativeMethods.IsWindow(hwnd))
                return false;
            if (!NativeMethods.IsChild(dialogHwnd, hwnd))
                return false;
            int id = NativeMethods.GetDlgCtrlID(hwnd);
            string cls = ClassOf(hwnd);
            if (IsUnsafeCommitControl(id, cls))
                return false;
            return AddressBarOwnsFocus(id, cls);
        }
        catch
        {
            return false;
        }
    }

    // Cheap re-check before Alt+D / SETTEXT / Enter: still a live #32770
    // file picker with an address band, not a "Save changes?" box.
    private static bool PickerStillSafe(IntPtr dialogHwnd)
    {
        try
        {
            if (!DialogStillSafe(dialogHwnd))
                return false;
            if (!IsDialogClass(dialogHwnd))
                return false;
            if (ClassifyPicker(dialogHwnd) == FileDialogKind.NotPicker)
                return false;
            if (FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "ToolbarWindow32") == IntPtr.Zero
                && FindAddressEdit(dialogHwnd) == IntPtr.Zero)
                return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsAddressFocused(IntPtr dialogHwnd, IntPtr addressEdit)
    {
        try
        {
            if (!IsOwnedAddressControl(dialogHwnd, addressEdit))
                return false;
            IntPtr focus = ReadGuiFocus(dialogHwnd);
            if (focus == IntPtr.Zero)
                return false;
            return IsOwnedAddressControl(dialogHwnd, focus);
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr ReadGuiFocus(IntPtr dialogHwnd)
    {
        try
        {
            uint tid = NativeMethods.GetWindowThreadProcessId(dialogHwnd, out _);
            if (tid == 0)
                return IntPtr.Zero;
            var info = new NativeMethods.GUITHREADINFO
            {
                cbSize = MarshalSizeOfGuiThreadInfo
            };
            if (!NativeMethods.GetGUIThreadInfo(tid, ref info))
                return IntPtr.Zero;
            return info.hwndFocus;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    // Marshal.SizeOf is the documented way to fill GUITHREADINFO.cbSize.
    private static readonly int MarshalSizeOfGuiThreadInfo =
        System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.GUITHREADINFO>();

    // Localized Alt+letter for the address bar ("A&ddress" → D). Cached.
    // explorerframe.dll,-12896; English fallback D. Never throws.
    private static char AddressBarAccelerator()
    {
        char cached = _addressBarAccelerator;
        if (cached != '\0')
            return cached;
        try
        {
            string src = Environment.ExpandEnvironmentVariables(
                @"@%SystemRoot%\system32\explorerframe.dll,-12896");
            var sb = new StringBuilder(256);
            if (NativeMethods.SHLoadIndirectString(src, sb, (uint)sb.Capacity, IntPtr.Zero) == 0)
            {
                string text = sb.ToString();
                int amp = text.IndexOf('&');
                if (amp >= 0 && amp + 1 < text.Length)
                {
                    char c = char.ToUpperInvariant(text[amp + 1]);
                    if (c is >= 'A' and <= 'Z')
                    {
                        _addressBarAccelerator = c;
                        return c;
                    }
                }
            }
        }
        catch { }
        _addressBarAccelerator = 'D';
        return 'D';
    }

    private static char _addressBarAccelerator;

    /// <summary>
    /// The two chords a common-item Explorer window binds for "put the
    /// keyboard in the address band". <see cref="ControlL"/> is the
    /// keyboard-map chord, sent as real input; <see cref="Accelerator"/> is
    /// the localized Alt+D menu mnemonic, posted at the picker HWND. Owner
    /// decision 2026-11-23: Ctrl+L is tried FIRST (the mechanism that works on
    /// every host, WinUI included) and Alt+D is the fallback.
    /// </summary>
    internal enum AddressChord
    {
        Accelerator,
        ControlL,
    }

    // Both chords re-check picker kind + address band first — a "Save
    // changes?" box must never see either one.
    //
    // Ctrl+L goes out as REAL input (SendInput) because a host that owns the
    // Alt menu routes the band through its accelerator table, which reads live
    // key state a posted message never sets — only real input reaches it.
    // Alt+D is posted at the picker HWND (ThioJoe uses Send() because a bare
    // PostMessage without the SYSKEY context bit is ignored); it is targeted at
    // this HWND so it cannot land in another window, and it is the FALLBACK
    // now that Ctrl+L leads.
    private static void SendAddressBarChord(
        IntPtr dialogHwnd, AddressChord chord = AddressChord.ControlL)
    {
        try
        {
            if (!PickerStillSafe(dialogHwnd))
                return;
            if (chord == AddressChord.ControlL)
            {
                // Ctrl+L must reach THE PICKER and nothing else. SendInput has
                // no HWND parameter — it is delivered to whatever owns the
                // keyboard focus — and Ctrl+L expands the address bar in a
                // normal Explorer window too (owner requirement 2026-11-23),
                // so a stray chord would hijack the owner's Explorer. Two
                // gates, re-checked here at the last instant, are the only way
                // to target it: the picker must be the FOREGROUND window AND
                // its own thread's keyboard focus must be inside the picker.
                // Together they mean the injected chord is routed into this
                // dialog, never another window. Never throws; fail closed.
                if (!IsForeground(dialogHwnd))
                    return;
                if (!FocusIsInsideDialog(dialogHwnd))
                    return;
                SnippetInjector.SendChord(
                    (ushort)NativeMethods.VK_CONTROL, 'L');
                return;
            }
            uint vk = (uint)AddressBarAccelerator();
            uint scanAlt = NativeMethods.MapVirtualKey(
                NativeMethods.VK_MENU, NativeMethods.MAPVK_VK_TO_VSC);
            uint scanKey = NativeMethods.MapVirtualKey(vk, NativeMethods.MAPVK_VK_TO_VSC);
            IntPtr altDown = MakeKeyLParam(scanAlt, sys: true, up: false);
            IntPtr keyDown = MakeKeyLParam(scanKey, sys: true, up: false);
            IntPtr keyUp = MakeKeyLParam(scanKey, sys: true, up: true);
            IntPtr altUp = MakeKeyLParam(scanAlt, sys: false, up: true);
            NativeMethods.PostMessage(
                dialogHwnd, NativeMethods.WM_SYSKEYDOWN, (IntPtr)NativeMethods.VK_MENU, altDown);
            NativeMethods.PostMessage(dialogHwnd, NativeMethods.WM_SYSKEYDOWN, (IntPtr)vk, keyDown);
            NativeMethods.PostMessage(dialogHwnd, NativeMethods.WM_SYSKEYUP, (IntPtr)vk, keyUp);
            NativeMethods.PostMessage(
                dialogHwnd, NativeMethods.WM_KEYUP, (IntPtr)NativeMethods.VK_MENU, altUp);
        }
        catch { }
    }

    private static IntPtr MakeKeyLParam(uint scan, bool sys, bool up)
    {
        uint lp = 1u | ((scan & 0xFFu) << 16);
        if (sys)
            lp |= 0x20000000;
        if (up)
            lp |= 0xC0000000;
        return unchecked((IntPtr)(nint)(int)lp);
    }

    private static void WaitForEditShows(IntPtr dialogHwnd, IntPtr editHwnd, string folder)
    {
        try
        {
            string want = (folder ?? string.Empty).TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var deadline = DateTime.UtcNow.AddMilliseconds(300);
            while (true)
            {
                if (!IsOwnedAddressControl(dialogHwnd, editHwnd))
                    return;
                string now = ReadEditText(editHwnd).TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (now.Length != 0 && string.Equals(now, want, StringComparison.OrdinalIgnoreCase))
                    return;
                if (DateTime.UtcNow >= deadline)
                    return;
                Thread.Sleep(25);
            }
        }
        catch { }
    }

    private static string ReadEditText(IntPtr editHwnd)
    {
        try
        {
            var text = new StringBuilder(4096);
            int copied = NativeMethods.SendMessageText(
                editHwnd, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text);
            return copied <= 0 ? string.Empty : text.ToString();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static IntPtr FindChild(IntPtr dialogHwnd, int id, string className)
    {
        IntPtr found = IntPtr.Zero;
        try
        {
            NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
            {
                try
                {
                    if (found == IntPtr.Zero
                        && NativeMethods.GetDlgCtrlID(hwnd) == id
                        && ClassOf(hwnd) == className)
                        found = hwnd;
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    // One posted Enter on the control that currently has address-bar focus
    // (ThioJoe). Cheap AddressBarOwnsFocus check is load-bearing: without
    // it a posted Enter is intercepted by IsDialogMessage as IDOK/Save.
    // Never SendMessage+PostMessage together (that is two keypresses).
    private static bool SendAddressEnter(IntPtr dialogHwnd)
    {
        try
        {
            if (!PickerStillSafe(dialogHwnd))
                return false;
            IntPtr focus = ReadGuiFocus(dialogHwnd);
            if (!IsOwnedAddressControl(dialogHwnd, focus))
                return false;
            IntPtr vk = (IntPtr)NativeMethods.VK_RETURN;
            IntPtr downL = (IntPtr)0x001C0001;
            IntPtr upL = unchecked((IntPtr)(nint)unchecked((int)0xC01C0001));
            if (!NativeMethods.PostMessage(focus, NativeMethods.WM_KEYDOWN, vk, downL))
                return false;
            return NativeMethods.PostMessage(focus, NativeMethods.WM_KEYUP, vk, upL);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Reads the dialog's current default button id. False when the reply
    /// could not be trusted (timeout, no window, or an empty DM_GETDEFID
    /// reply) — a failed read must NOT be read as "the default was IDOK",
    /// because restoring it would re-arm a Save the Cancel parking exists to
    /// prevent.
    /// </summary>
    private static bool TryReadDefId(IntPtr dialogHwnd, out int id)
    {
        id = 0;
        try
        {
            if (!NativeMethods.IsWindow(dialogHwnd) || !IsDialogClass(dialogHwnd))
                return false;
            IntPtr result;
            IntPtr ok = NativeMethods.SendMessageTimeout(
                dialogHwnd, NativeMethods.DM_GETDEFID, IntPtr.Zero, IntPtr.Zero,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out result);
            if (ok == IntPtr.Zero)
                return false;
            int value = unchecked((int)((ulong)(nint)result & 0xFFFF));
            if (value == 0)
                return false;
            id = value;
            return true;
        }
        catch
        {
            id = 0;
            return false;
        }
    }

    private static void SetDefId(IntPtr dialogHwnd, int id)
    {
        try
        {
            if (!NativeMethods.IsWindow(dialogHwnd) || !IsDialogClass(dialogHwnd))
                return;
            NativeMethods.SendMessageTimeout(
                dialogHwnd, NativeMethods.DM_SETDEFID, (IntPtr)id, IntPtr.Zero,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out _);
        }
        catch { }
    }

    private static string ClassOf(IntPtr hwnd)
    {
        try
        {
            var cls = new StringBuilder(256);
            return NativeMethods.GetClassName(hwnd, cls, cls.Capacity) > 0 ? cls.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool SetEditText(IntPtr dialogHwnd, IntPtr editHwnd, string folder)
    {
        try
        {
            if (!PickerStillSafe(dialogHwnd) || !IsOwnedAddressControl(dialogHwnd, editHwnd))
                return false;
            // WM_SETTEXT returns non-zero on success.
            return NativeMethods.SendMessageText(
                editHwnd, NativeMethods.WM_SETTEXT, IntPtr.Zero, new StringBuilder(folder)) != 0;
        }
        catch
        {
            return false;
        }
    }

    private const uint CommitTimeoutMs = NativeMethods.MessageTimeoutMs;

    /// <inheritdoc/>
    public string ReadAddressFingerprint(IntPtr dialogHwnd) => AddressFingerprint(dialogHwnd);

    /// <inheritdoc/>
    public bool TryHighlight(IntPtr dialogHwnd, string fullPath)
    {
        try
        {
            if (DialogListHighlight.BareName(fullPath) is null)
                return false;
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return false;
            ApplyHighlight(dialogHwnd, fullPath, static () => false, static () => { });
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public void ApplyHighlight(IntPtr dialogHwnd, string fullPath, Func<bool> superseded, Action completed)
    {
        try
        {
            string? name = DialogListHighlight.BareName(fullPath);
            if (name is null || dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
            {
                try { AppLogger.SelectionPainted(dialogHwnd, SelectionPaintKinds.Dialog, false, SelectionPaintMiss.NotReady); } catch { }
                Signal(completed);
                return;
            }

            // The queue thread is the WPF dispatcher. Painting here would
            // freeze the search list, and a selection started on that
            // thread does not show in the dialog. One STA thread paints,
            // then tells the shared queue it can light the next row.
            var sta = new Thread(() =>
            {
                bool painted = false;
                string miss = SelectionPaintMiss.NotReady;
                try
                {
                    if (superseded())
                    {
                        miss = SelectionPaintMiss.Superseded;
                    }
                    else if (NativeMethods.IsWindow(dialogHwnd) && !InFlight.ContainsKey((nint)dialogHwnd))
                    {
                        miss = SelectHighlighted(dialogHwnd, name, fullPath, superseded);
                        painted = miss.Length == 0;
                    }
                }
                catch { painted = false; }
                finally
                {
                    try { AppLogger.SelectionPainted(dialogHwnd, SelectionPaintKinds.Dialog, painted, painted ? string.Empty : miss); } catch { }
                    Signal(completed);
                }
            });
            sta.SetApartmentState(ApartmentState.STA);
            sta.IsBackground = true;
            sta.Start();
        }
        catch
        {
            Signal(completed);
        }
    }

    private static void Signal(Action? completed)
    {
        try { completed?.Invoke(); } catch { }
    }

    /// <inheritdoc/>
    public bool FocusItemsView(IntPtr dialogHwnd)
    {
        try
        {
            if (!IsForeground(dialogHwnd))
                return false;
            IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
            return list != IntPtr.Zero && FocusWindow(list);
        }
        catch
        {
            return false;
        }
    }

    // How long a search Enter waits for the new folder's file list to exist
    // before giving the keyboard back. The place thread only — never the UI.
    private const int ListReadyTimeoutMs = 1500;
    private const int ListReadyPollMs = 40;

    private static void FocusItemsViewWhenReady(IntPtr dialogHwnd)
    {
        try
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(ListReadyTimeoutMs);
            while (NativeMethods.IsWindow(dialogHwnd) && IsForeground(dialogHwnd))
            {
                IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
                if (list != IntPtr.Zero
                    && FocusWindow(list)
                    && FilePickerProbe.FocusIsItemsView(dialogHwnd))
                    return;
                if (DateTime.UtcNow >= deadline)
                    return;
                Thread.Sleep(ListReadyPollMs);
            }
        }
        catch { }
    }

    // Selects one direct child in the dialog's own file list. Does not press
    // Enter. The Items View names a row that is not on screen yet
    // (ItemContainer). That row has no selection until it is realized, and
    // realizing it brings that one row into view — the same idea as
    // Explorer's ensure-visible. It is not a page through the folder.
    // A list that already built the row is selected by name.
    // One attempt can still miss, so this worker (never the UI thread)
    // re-reads the list, tries the items view then its parent then the
    // dialog, and stops when the selection or the file-name box shows the
    // name. It gives up inside ~800ms so the shared queue can light the
    // next row — and at once when <paramref name="superseded"/> says a
    // newer choice is already waiting. Never throws.
    // Returns selection.painted attribution: empty when the name shows,
    // else the last attempt's <see cref="SelectionPaintMiss"/> reason
    // (not-ready = window died mid-paint; not-found = no UIA row to click;
    // not-shown = clicked but the verify never saw the name; superseded =
    // a newer choice took over and this paint stopped early).
    private static string SelectHighlighted(
        IntPtr dialogHwnd, string bareName, string fullPath, Func<bool> superseded)
    {
        string miss = TrySelectUntil(dialogHwnd, bareName, superseded, out bool found);
        if (found)
            return string.Empty;
        // A grouped list (Downloads) draws only the rows on screen and
        // will not name a file that is further up or down. One date
        // search brings that file onto the screen, then the same select
        // runs again. A list that is not newest-first is left where it is.
        if (miss == SelectionPaintMiss.NotFound)
        {
            if (superseded())
                return SelectionPaintMiss.Superseded;
            if (BringIntoViewByDate(dialogHwnd, bareName, fullPath, superseded))
            {
                miss = TrySelectUntil(dialogHwnd, bareName, superseded, out found);
                if (found)
                    return string.Empty;
            }
        }
        // A tile list such as CascadeProjects can draw the folders and
        // still not name them to UI Automation, so the lookup above misses
        // every row. The list's own typing selects that name. Downloads is
        // a real items view and is already handled above.
        if (miss == SelectionPaintMiss.NotFound)
        {
            if (superseded())
                return SelectionPaintMiss.Superseded;
            if (TypeNameIntoList(dialogHwnd, bareName))
                return string.Empty;
        }
        return miss;
    }

    private static string TrySelectUntil(
        IntPtr dialogHwnd, string bareName, Func<bool> superseded, out bool found)
    {
        found = false;
        string miss = SelectionPaintMiss.NotFound;
        var deadline = DateTime.UtcNow.AddMilliseconds(HighlightConfirmTimeoutMs);
        while (true)
        {
            // Before any work: a newer choice takes over, and the queue
            // holds this paint's remaining budget to the next tick.
            if (superseded())
                return SelectionPaintMiss.Superseded;
            try
            {
                if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                    return SelectionPaintMiss.NotReady;
                IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
                bool attempted = false;
                if (list != IntPtr.Zero && TrySelectHandle(list, bareName))
                    attempted = true;
                if (!attempted)
                {
                    IntPtr parent = list == IntPtr.Zero ? IntPtr.Zero : NativeMethods.GetParent(list);
                    if (parent != IntPtr.Zero && parent != dialogHwnd && TrySelectHandle(parent, bareName))
                        attempted = true;
                }
                if (!attempted)
                    attempted = TrySelectHandle(dialogHwnd, bareName);
                if (attempted && SelectionShows(dialogHwnd, bareName))
                {
                    found = true;
                    return string.Empty;
                }
                miss = attempted ? SelectionPaintMiss.NotShown : SelectionPaintMiss.NotFound;
            }
            catch { }
            if (DateTime.UtcNow >= deadline)
                return miss;
            Thread.Sleep(HighlightConfirmPollMs);
        }
    }

    // The shell list kept the last typed name. Zero until the first one.
    private static long _lastTypedName;

    // Types <paramref name="bareName"/> into the file list. Used when the
    // list is on screen but UI Automation cannot see its rows. Does not
    // go through the keyboard hook, so the search text is unchanged.
    // True when the focused row's name is this file. Never throws.
    private static bool TypeNameIntoList(IntPtr dialogHwnd, string bareName)
    {
        try
        {
            if (string.IsNullOrEmpty(bareName))
                return false;
            IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
            if (list == IntPtr.Zero || ListNamesRows(list))
                return false;
            int wait = DialogTypeAhead.WaitBefore(
                Environment.TickCount64, _lastTypedName, DialogTypeAhead.GapMs);
            if (wait > 0)
                Thread.Sleep(wait);
            uint current = NativeMethods.GetCurrentThreadId();
            uint owner = NativeMethods.GetWindowThreadProcessId(list, out _);
            bool attached = current != owner && NativeMethods.AttachThreadInput(current, owner, true);
            try
            {
                NativeMethods.SetFocus(list);
                foreach (char ch in bareName)
                {
                    NativeMethods.SendMessageTimeout(
                        list, 0x0102, (IntPtr)ch, IntPtr.Zero,
                        NativeMethods.SMTO_NORMAL | NativeMethods.SMTO_ABORTIFHUNG,
                        NativeMethods.MessageTimeoutMs, out _);
                }
            }
            finally
            {
                if (attached)
                    NativeMethods.AttachThreadInput(current, owner, false);
            }
            _lastTypedName = Environment.TickCount64;
            Thread.Sleep(200);
            return FocusedRowIs(bareName);
        }
        catch
        {
            return false;
        }
    }

    // True when this window is a real items view that names its rows.
    // A tile list that only draws pictures reports no rows.
    private static bool ListNamesRows(IntPtr list)
    {
        try
        {
            AutomationElement? view = AutomationElement.FromHandle(list);
            if (view is null)
                return false;
            if (view.Current.ControlType == ControlType.List)
                return true;
            return view.FindAll(
                TreeScope.Children,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Count > 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool FocusedRowIs(string bareName)
    {
        try
        {
            AutomationElement? node = AutomationElement.FocusedElement;
            for (int i = 0; i < 6 && node is not null; i++)
            {
                string name;
                try { name = node.Current.Name ?? string.Empty; }
                catch { name = string.Empty; }
                if (DialogListHighlight.ItemNameMatches(name, bareName))
                    return true;
                try { node = TreeWalker.ControlViewWalker.GetParent(node); }
                catch { break; }
            }
        }
        catch { }
        return false;
    }

    // At most this many jumps. Each jump halves the remaining list.
    private const int DateScrollJumps = 6;
    private const int DateScrollSettleMs = 180;

    private static bool BringIntoViewByDate(
        IntPtr dialogHwnd, string bareName, string fullPath, Func<bool> superseded)
    {
        try
        {
            if (superseded())
                return false;
            if (string.IsNullOrEmpty(fullPath) || (!File.Exists(fullPath) && !Directory.Exists(fullPath)))
                return false;
            string? folder = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(folder))
                return false;
            IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
            if (list == IntPtr.Zero)
                return false;
            AutomationElement? view = AutomationElement.FromHandle(list);
            if (view is null
                || !TryPattern(view, ScrollPattern.Pattern, out object? scrollObj)
                || scrollObj is not ScrollPattern scroll)
                return false;
            if (NameIsDrawn(view, bareName))
                return true;
            if (!DrawnRowsAreNewestFirst(view, folder))
                return false;

            DateTime when = File.GetLastWriteTimeUtc(fullPath);
            double lo = 0;
            double hi = 100;
            for (int jump = 0; jump < DateScrollJumps; jump++)
            {
                // Each further jump scrolls the user's list: stop the whole
                // walk the moment a newer choice waits, so an obsolete row
                // never moves the list around under the person.
                if (superseded())
                    return false;
                if (!TryDrawnSpan(view, folder, out DateTime newest, out DateTime oldest))
                    return false;
                if (NameIsDrawn(view, bareName))
                    return true;
                DialogListScroll.Way way = DialogListScroll.Place(when, newest, oldest);
                if (way == DialogListScroll.Way.Here)
                    return NameIsDrawn(view, bareName);
                double current;
                try { current = scroll.Current.VerticalScrollPercent; }
                catch { return false; }
                if (double.IsNaN(current))
                    current = 0;
                if (way == DialogListScroll.Way.Newer)
                    hi = current;
                else
                    lo = current;
                double next = (lo + hi) / 2;
                if (Math.Abs(next - current) < 1)
                    return false;
                try { scroll.SetScrollPercent(ScrollPattern.NoScroll, next); }
                catch { return false; }
                Thread.Sleep(DateScrollSettleMs);
            }
            return NameIsDrawn(view, bareName);
        }
        catch
        {
            return false;
        }
    }

    private static bool NameIsDrawn(AutomationElement view, string bareName)
    {
        try
        {
            foreach (AutomationElement item in view.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)))
            {
                string name;
                try { name = item.Current.Name; }
                catch { continue; }
                if (DialogListHighlight.ItemNameMatches(name, bareName))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static bool DrawnRowsAreNewestFirst(AutomationElement view, string folder)
    {
        List<DateTime> times = DrawnTimes(view, folder);
        if (times.Count < 2)
            return false;
        for (int i = 1; i < times.Count; i++)
        {
            if (times[i] > times[i - 1])
                return false;
        }
        return true;
    }

    private static bool TryDrawnSpan(AutomationElement view, string folder, out DateTime newest, out DateTime oldest)
    {
        newest = DateTime.MinValue;
        oldest = DateTime.MaxValue;
        List<DateTime> times = DrawnTimes(view, folder);
        if (times.Count == 0)
            return false;
        foreach (DateTime time in times)
        {
            if (time > newest)
                newest = time;
            if (time < oldest)
                oldest = time;
        }
        return true;
    }

    private static List<DateTime> DrawnTimes(AutomationElement view, string folder)
    {
        var times = new List<DateTime>();
        try
        {
            foreach (AutomationElement item in view.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)))
            {
                string name;
                try { name = item.Current.Name; }
                catch { continue; }
                if (string.IsNullOrEmpty(name))
                    continue;
                string path = Path.Combine(folder, name);
                try
                {
                    if (!File.Exists(path) && !Directory.Exists(path))
                        continue;
                    times.Add(File.GetLastWriteTimeUtc(path));
                }
                catch { }
            }
        }
        catch { }
        return times;
    }

    // How long one highlight paint keeps confirming before giving up.
    // Worker thread only — never the UI thread.
    private const int HighlightConfirmTimeoutMs = 800;
    private const int HighlightConfirmPollMs = 40;

    /// <summary>
    /// True when the dialog already shows <paramref name="bareName"/>: its
    /// list selection contains the name (suffix-tolerant, like the live
    /// test's check) or the file-name box shows it (an Open list echoes the
    /// selection there). Read-only UIA + one edit read. Never throws.
    /// </summary>
    private static bool SelectionShows(IntPtr dialogHwnd, string bareName)
    {
        try
        {
            IntPtr edit = FindFileNameEdit(dialogHwnd);
            if (edit != IntPtr.Zero
                && string.Equals(ReadEditText(edit), bareName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        catch { }
        try
        {
            IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
            if (list == IntPtr.Zero)
                return false;
            AutomationElement? view = AutomationElement.FromHandle(list);
            if (view is null
                || !view.TryGetCurrentPattern(SelectionPattern.Pattern, out object? pattern)
                || pattern is not SelectionPattern selection)
                return false;
            foreach (AutomationElement item in selection.Current.GetSelection())
            {
                string name;
                try { name = item.Current.Name; }
                catch { continue; }
                if (DialogListHighlight.ItemNameMatches(name, bareName))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static bool TrySelectHandle(IntPtr hwnd, string bareName)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        try
        {
            AutomationElement? root = AutomationElement.FromHandle(hwnd);
            return root is not null && TrySelectIn(root, bareName);
        }
        catch
        {
            return false;
        }
    }

    private static bool TrySelectIn(AutomationElement root, string bareName)
    {
        try
        {
            AutomationElement? host = FindContainerHost(root);
            if (host is not null
                && TryPattern(host, ItemContainerPattern.Pattern, out object? containerObj)
                && containerObj is ItemContainerPattern container)
            {
                AutomationElement? byProperty = container.FindItemByProperty(
                    null, AutomationElement.NameProperty, bareName);
                if (byProperty is not null && InvokeSelect(byProperty, bareName))
                    return true;
            }
        }
        catch { }

        try
        {
            AutomationElement? exact = root.FindFirst(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, bareName));
            if (exact is not null && InvokeSelect(exact, bareName))
                return true;
        }
        catch { }

        return TryMatchRealized(root, bareName);
    }

    // The Items View list owns ItemContainer. The Win32 items-view window
    // usually is that list. A host pane is not, so the pattern is then on
    // a descendant. Never throws.
    private static AutomationElement? FindContainerHost(AutomationElement root)
    {
        try
        {
            if (TryPattern(root, ItemContainerPattern.Pattern, out _))
                return root;
        }
        catch { }
        try
        {
            return root.FindFirst(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.IsItemContainerPatternAvailableProperty, true));
        }
        catch
        {
            return null;
        }
    }

    // Suffix-tolerant walk over realized rows only ("name" plus the
    // dialog's own ", Type: …" suffix). Two passes: exact names first,
    // suffix matches second — a "notes - Copy" row enumerating before the
    // real "notes" row must never steal its click (live-proven 2026-09-28:
    // prefix-collision rows took the selection). One unreadable row must
    // not poison the rest: a throwing Name getter used to abort the whole
    // walk, so every row after one bad element reported not-found. Never
    // throws.
    private static bool TryMatchRealized(AutomationElement root, string bareName)
    {
        try
        {
            AutomationElementCollection items = root.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
            int count = Math.Min(items.Count, 200);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    AutomationElement item;
                    try { item = items[i]; }
                    catch { continue; }
                    string name;
                    try { name = item.Current.Name; }
                    catch { continue; }
                    bool cell;
                    try
                    {
                        cell = pass == 0
                            ? string.Equals(name, bareName, StringComparison.OrdinalIgnoreCase)
                            : DialogListHighlight.ItemNameMatches(name, bareName);
                        if (cell)
                            cell = InvokeSelect(item, bareName);
                    }
                    catch { continue; }
                    if (cell)
                        return true;
                }
            }
        }
        catch { }
        return false;
    }

    // A virtualized row has no selection until Realize, and Windows 11
    // reports that row as on-screen. Realize returns before the row can
    // be selected; waiting out that beat, then one ScrollIntoView, is
    // what moves the list to that file. Never throws.
    private static bool InvokeSelect(AutomationElement item, string bareName)
    {
        try
        {
            bool virtualized = TryPattern(item, VirtualizedItemPattern.Pattern, out object? virtObj);
            DialogRowSelectPlan plan = DialogRowSelectPlan.For(virtualized, !virtualized && IsOffscreen(item));
            if (plan.Realize && virtObj is VirtualizedItemPattern virt)
            {
                virt.Realize();
                // The row stays unselectable for a short beat after Realize.
                // Checking at once reports not-found and the list never moves.
                WaitUntilSelectable(item);
            }
            if (!TryName(item, out string name) || !DialogListHighlight.ItemNameMatches(name, bareName))
                return false;
            if (plan.ScrollIntoView)
                TryScrollIntoView(item);
            if (!TryPattern(item, SelectionItemPattern.Pattern, out object? selObj)
                || selObj is not SelectionItemPattern selection)
                return false;
            selection.Select();
            return true;
        }
        catch
        {
            return false;
        }
    }

    // How long one off-screen row may take to become selectable after
    // Realize. Worker thread only. One row, not a pass through the folder.
    private const int RealizeReadyTimeoutMs = 300;
    private const int RealizeReadyPollMs = 40;

    private static void WaitUntilSelectable(AutomationElement item)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(RealizeReadyTimeoutMs);
        while (true)
        {
            if (TryPattern(item, SelectionItemPattern.Pattern, out _))
                return;
            if (DateTime.UtcNow >= deadline)
                return;
            Thread.Sleep(RealizeReadyPollMs);
        }
    }

    private static bool TryPattern(AutomationElement item, AutomationPattern pattern, out object? value)
    {
        value = null;
        try
        {
            return item.TryGetCurrentPattern(pattern, out value) && value is not null;
        }
        catch
        {
            value = null;
            return false;
        }
    }

    private static bool IsOffscreen(AutomationElement item)
    {
        try { return item.Current.IsOffscreen; }
        catch { return false; }
    }

    private static bool TryName(AutomationElement item, out string name)
    {
        name = string.Empty;
        try
        {
            name = item.Current.Name ?? string.Empty;
            return name.Length != 0;
        }
        catch
        {
            return false;
        }
    }

    private static void TryScrollIntoView(AutomationElement item)
    {
        try
        {
            if (TryPattern(item, ScrollItemPattern.Pattern, out object? scrollObj)
                && scrollObj is ScrollItemPattern scroll)
                scroll.ScrollIntoView();
        }
        catch { }
    }

    // Search Enter. The caller already holds the in-flight slot. Repeats the
    // gates at the last instant. A file writes the exact name, then posts
    // one click on Open or Save. A folder steps in and does not press the
    // button. Never throws.
    private static bool Place(IntPtr dialogHwnd, string fullPath, bool isFolder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fullPath))
                return false;
            bool exists = isFolder ? Directory.Exists(fullPath) : File.Exists(fullPath);
            var kind = ClassifyPicker(dialogHwnd);
            bool foreground = IsForeground(dialogHwnd);
            bool alive = dialogHwnd != IntPtr.Zero && NativeMethods.IsWindow(dialogHwnd);
            DialogPlaceKind action = DialogPlacePolicy.Decide(kind, isFolder, alive, foreground, exists);
            if (action == DialogPlaceKind.NavigateFolder)
                return TryNavigateAddressBar(dialogHwnd, fullPath, requireForeground: true);
            if (action == DialogPlaceKind.CommitFile)
                return CommitFile(dialogHwnd, Path.GetFileName(fullPath), kind);
            return false;
        }
        catch
        {
            return false;
        }
    }

    // The name is written as text. Typing it would drop Shift, so "(" in
    // "Invoice (1).pdf" would be sent as "9" and the button would open the
    // wrong file. The click is posted only after the box shows this name.
    private static bool CommitFile(IntPtr dialogHwnd, string name, FileDialogKind kind)
    {
        if (!DialogPlacePolicy.IsBareFileName(name))
            return false;
        if (!LastInstant(dialogHwnd, kind))
            return false;
        IntPtr edit = FindFileNameEdit(dialogHwnd);
        if (!IsFileNameEdit(dialogHwnd, edit))
            return false;
        if (NativeMethods.SendMessageText(
                edit, NativeMethods.WM_SETTEXT, IntPtr.Zero, new StringBuilder(name)) == 0)
            return false;
        if (!string.Equals(ReadEditText(edit), name, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!NativeMethods.IsWindow(dialogHwnd) || !LastInstant(dialogHwnd, kind))
            return false;
        IntPtr button = FindChild(dialogHwnd, NativeMethods.IDOK, "Button");
        if (button == IntPtr.Zero || !NativeMethods.IsWindow(button))
            return false;
        return NativeMethods.PostMessage(button, NativeMethods.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
    }

    private static bool FocusWindow(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
                return false;
            uint current = NativeMethods.GetCurrentThreadId();
            uint owner = NativeMethods.GetWindowThreadProcessId(hwnd, out _);
            uint foreground = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out _);
            NativeMethods.AttachThreadInput(current, foreground, true);
            NativeMethods.AttachThreadInput(current, owner, true);
            try
            {
                NativeMethods.SetForegroundWindow(hwnd);
                NativeMethods.SetFocus(hwnd);
                return true;
            }
            finally
            {
                NativeMethods.AttachThreadInput(current, owner, false);
                NativeMethods.AttachThreadInput(current, foreground, false);
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool IsForeground(IntPtr dialogHwnd) =>
        dialogHwnd != IntPtr.Zero
        && ExplorerContextService.GetForegroundRoot(NativeMethods.GetForegroundWindow()) == dialogHwnd;

    /// <summary>
    /// True when the keyboard focus of the dialog's OWN thread is a child of
    /// this dialog. This is the second gate that lets a real Ctrl+L be
    /// targeted: <c>SendInput</c> has no HWND, so the chord goes wherever the
    /// focused window routes it, and Ctrl+L expands the address bar in a plain
    /// Explorer window too. Requiring the picker's thread to hold focus INSIDE
    /// the picker — combined with it being the foreground window in
    /// <see cref="SendAddressBarChord"/> — means the injected chord can only be
    /// seen by this dialog and not by the owner's Explorer or another app.
    /// Fail closed (false) on any unreadable state. Never throws.
    /// </summary>
    internal static bool FocusIsInsideDialog(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return false;
            IntPtr focus = ReadGuiFocus(dialogHwnd);
            if (focus == IntPtr.Zero)
                return false;
            // The picker itself, or any of its child controls (the file list,
            // the folder box, the address edit) all count as "inside".
            return focus == dialogHwnd || NativeMethods.IsChild(dialogHwnd, focus);
        }
        catch
        {
            return false;
        }
    }

    private static bool LastInstant(IntPtr dialogHwnd, FileDialogKind expected)
    {
        try
        {
            if (!NativeMethods.IsWindow(dialogHwnd) || !IsForeground(dialogHwnd))
                return false;
            if (!IsDialogClass(dialogHwnd) || !HasAddressBand(dialogHwnd))
                return false;
            return ClassifyPicker(dialogHwnd) == expected;
        }
        catch
        {
            return false;
        }
    }

    // 1148 Edit or combo, or the modern Save file-name box (1001 Edit).
    // Never the 1001 address toolbar and never the address edit 41477.
    private static IntPtr FindFileNameEdit(IntPtr dialogHwnd)
    {
        IntPtr edit = FindChild(dialogHwnd, NativeMethods.DialogFileNameControlId, "Edit");
        if (edit != IntPtr.Zero)
            return edit;
        IntPtr combo = FindChild(dialogHwnd, NativeMethods.DialogFileNameControlId, "ComboBox");
        if (combo == IntPtr.Zero)
            combo = FindChild(dialogHwnd, NativeMethods.DialogFileNameControlId, "ComboBoxEx32");
        if (combo != IntPtr.Zero)
            return combo;
        return FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "Edit");
    }

    private static bool IsFileNameEdit(IntPtr dialogHwnd, IntPtr edit)
    {
        try
        {
            if (edit == IntPtr.Zero || !NativeMethods.IsWindow(edit))
                return false;
            if (!NativeMethods.IsChild(dialogHwnd, edit))
                return false;
            int id = NativeMethods.GetDlgCtrlID(edit);
            string cls = ClassOf(edit);
            if (id == NativeMethods.DialogAddressEditId)
                return false;
            if (id == NativeMethods.DialogFileNameControlId
                && cls is "Edit" or "ComboBox" or "ComboBoxEx32")
                return true;
            return id == NativeMethods.DialogAddressBandId && cls == "Edit";
        }
        catch
        {
            return false;
        }
    }

    // Static core of ReadAddressFingerprint (pollable from the move-confirm
    // loop without an instance). Reads ONLY a 1001 ToolbarWindow32 (the
    // breadcrumb): a 1001 Edit on modern Save dialogs is the FILENAME box
    // (proven live — [0:ComboBox][1001:Edit]), whose text never moves with
    // navigation, so first-1001-wins made the fingerprint Z-order luck
    // (green in isolation, red under load when the filename box enumerated
    // first and the hash never changed).
    private static string AddressFingerprint(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero)
                return "none";
            string address = string.Empty;
            NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
            {
                try
                {
                    if (address.Length == 0
                        && NativeMethods.GetDlgCtrlID(hwnd) == NativeMethods.DialogAddressBandId
                        && ClassOf(hwnd) == "ToolbarWindow32")
                    {
                        var text = new StringBuilder(512);
                        if (NativeMethods.SendMessageText(
                                hwnd, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text) > 0)
                            address = text.ToString();
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return AppLogger.FolderId(address);
        }
        catch
        {
            return "none";
        }
    }
}
