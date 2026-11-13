# Classifier verification: real Explorer + real keys + real app + UIA asserts.
# Cases A-H (required) + I (header strictness, documented extra).
# Positive case asserts interception; negative cases assert NO popup AND the
# keystroke passed through untouched (target text contains the typed char).
# No new dependencies. Exit 0 = all pass, 1 = failure. Cleans up everything.
param(
    [string]$Fixture = 'C:\ExplorerTypeSearch-Test\',
    [string]$AppExe = '',
    [string]$EverythingDll = '',
    [int]$AbsentSec = 3,
    [string[]]$Include = @('A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I')
)
$ErrorActionPreference = 'Stop'
$checks = @()
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    $script:checks += [pscustomobject]@{ Name = $name; Result = ($(if ($ok) { 'PASS' } else { 'FAIL' })); Detail = $detail }
    echo "[$($script:checks[-1].Result)] $name $detail"
}
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class Win32 {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder b, int n);
  public static string ClassOf(IntPtr h) { var b = new StringBuilder(256); GetClassName(h, b, 256); return b.ToString(); }
  public static string RootClassOf(IntPtr h) { var r = GetAncestor(h, 2); if (r == IntPtr.Zero) { r = h; } return ClassOf(r); }
}
'@
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
function Test-Locked {
    # LogonUI.exe exists only while the lock/login screen owns the input
    # desktop. Any setup failure under lock is environmental, never an app
    # verdict - callers throw ENVIRONMENT-BLOCKED instead of failing checks.
    return ($null -ne (Get-Process -Name LogonUI -ErrorAction SilentlyContinue))
}

$esSrc = @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class Ev3 {
  [DllImport("DLLPATH", CharSet=CharSet.Unicode)] public static extern void Everything_SetSearchW(string s);
  [DllImport("DLLPATH")] public static extern void Everything_SetMax(uint m);
  [DllImport("DLLPATH", CharSet=CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool Everything_QueryW(bool w);
  [DllImport("DLLPATH")] public static extern uint Everything_GetNumResults();
  [DllImport("DLLPATH", CharSet=CharSet.Unicode)] public static extern void Everything_GetResultFullPathNameW(uint i, StringBuilder b, uint n);
  [DllImport("DLLPATH")] public static extern void Everything_Reset();
}
'@
Add-Type -TypeDefinition ($esSrc.Replace('DLLPATH', $EverythingDll.Replace('\', '\\')))
function Es-Indexed([string]$name) {
    [Ev3]::Everything_SetSearchW("`"$Fixture`" $name"); [Ev3]::Everything_SetMax(5)
    if (-not [Ev3]::Everything_QueryW($true)) { [Ev3]::Everything_Reset(); return $false }
    $hit = $false
    for ($i = 0; $i -lt [Ev3]::Everything_GetNumResults(); $i++) {
        $b = New-Object Text.StringBuilder(32768); [Ev3]::Everything_GetResultFullPathNameW($i, $b, 32768)
        if ($b.ToString().StartsWith($Fixture, [StringComparison]::OrdinalIgnoreCase)) { $hit = $true; break }
    }
    [Ev3]::Everything_Reset(); return $hit
}

$popupCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.Popup')
function Find-Popup { return [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $popupCond) }
function Wait-Popup([int]$sec) {
    $deadline = (Get-Date).AddSeconds($sec); $p = $null
    while ((Get-Date) -lt $deadline) {
        $p = Find-Popup; if ($p) { break }; Start-Sleep -Milliseconds 250
    }
    return $p
}
function Test-NoPopup([int]$sec) {
    # Absence must hold for the FULL window: a late false positive still fails.
    $deadline = (Get-Date).AddSeconds($sec)
    while ((Get-Date) -lt $deadline) {
        if (Find-Popup) { return $false }; Start-Sleep -Milliseconds 250
    }
    return $true
}
function Dismiss-Popup([object]$sh) {
    [void]$sh.SendKeys('{ESC}'); Start-Sleep -Milliseconds 600
    if (Find-Popup) { [void]$sh.SendKeys('{ESC}'); Start-Sleep -Milliseconds 800 }
    return ($null -eq (Find-Popup))
}
function Get-Focused { return [Windows.Automation.AutomationElement]::FocusedElement }
function Focus-Sig {
    try {
        $f = Get-Focused
        if (-not $f) { return '<null>' }
        return "$($f.Current.ControlType.ProgrammaticName)|$($f.Current.ClassName)|$($f.Current.AutomationId)|$($f.Current.Name)"
    } catch { return "<err $_>" }
}
function Fg-Sig {
    $fg = [Win32]::GetForegroundWindow()
    return "fg=$([Win32]::ClassOf($fg)) root=$([Win32]::RootClassOf($fg))"
}
function Confirm-Foreground([IntPtr]$hwnd, [string]$caseName) {
    # Gate EVERY test keystroke: if foreground left our Explorer window since
    # setup verification, re-restore once; if still wrong, FAIL the case
    # WITHOUT typing so no stray key lands in a user app (editor, terminal).
    # Returns $true only when typing is safe.
    if ([Win32]::GetForegroundWindow() -eq $hwnd) { return $true }
    try { [void][Win32]::SetForegroundWindow($hwnd) } catch {}
    Start-Sleep -Milliseconds 700
    if ([Win32]::GetForegroundWindow() -eq $hwnd) {
        echo "gate[${caseName}] foreground re-asserted before typing"
        return $true
    }
    Check "${caseName}: foreground stolen before typing - keystroke withheld" $false (Fg-Sig)
    return $false
}
function Read-Text([object]$el) {
    try {
        $vp = $el.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
        if ($vp -and $vp.Current.Value) { return $vp.Current.Value }
    } catch {}
    try { return "$($el.Current.Name)" } catch { return '' }
}
function Shoot([string]$tag) {
    try {
        $vs = [Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object Drawing.Bitmap -ArgumentList @($vs.Width, $vs.Height)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($vs.X, $vs.Y, 0, 0, $bmp.Size)
        $p = Join-Path $env:TEMP "ets-cls-$tag.png"; $bmp.Save($p); $g.Dispose(); $bmp.Dispose()
        echo "shot[$tag]: $p"
    } catch { echo "shot[$tag] failed: $_" }
}
function Focus-ListItem([object]$rootEl) {
    $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
    $it = $rootEl.FindFirst([Windows.Automation.TreeScope]::Descendants, $c)
    if (-not $it) { return $false }
    try { $it.SetFocus() } catch { return $false }
    Start-Sleep -Milliseconds 600
    return ((Focus-Sig) -like 'ControlType.ListItem|UIItem|*')
}
function Restore-Explorer([IntPtr]$hwnd) {
    # Foreground can be stolen at any time (OS notifications, or a live user
    # on this desktop). Re-assert our Explorer window with a long deadline to
    # ride out brief contention. State-based, never masks setup checks.
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline) {
        try { [void][Win32]::SetForegroundWindow($hwnd) } catch {}
        Start-Sleep -Milliseconds 500
        if ([Win32]::RootClassOf([Win32]::GetForegroundWindow()) -eq 'CabinetWClass') { return $true }
    }
    return $false
}
function Find-PropertiesDialog {
    # Retried: under a loaded/contended desktop a single UIA enumeration can
    # miss a top-level window. A genuinely closed dialog stays absent.
    $deadline = (Get-Date).AddSeconds(2)
    while ($true) {
        try {
            $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ClassNameProperty, '#32770')
            $all = @([Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $c))
            foreach ($el in $all) {
                try { if ("$($el.Current.Name)" -like '*Properties*') { return $el } } catch {}
            }
        } catch {}
        if ((Get-Date) -ge $deadline) { return $null }
        Start-Sleep -Milliseconds 400
    }
}
function Open-PropertiesViaMenu([object]$sh, [object]$rootEl) {
    # Real-keyboard fallback (SAME case E, same dialog): WSH Alt+Enter is
    # environmentally inert on this box (Probe-AltChord: synthetic Alt chords
    # are ignored even with no hook installed). Apps-key opens the context
    # menu (plain key - synthetic plain keys work); UIA-observed
    # Down-navigation reaches Properties; Enter opens the sheet. Every
    # keystroke is real; UIA only observes. Returns $true only with a live
    # dialog found afterwards.
    $fc = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, 'Empty Folder')
    $folderItem = $rootEl.FindFirst([Windows.Automation.TreeScope]::Descendants, $fc)
    if (-not $folderItem) { return $false }
    try { $folderItem.SetFocus() } catch { return $false }
    Start-Sleep -Milliseconds 600
    [void]$sh.SendKeys('{APPSKEY}'); Start-Sleep -Milliseconds 1000
    if (-not ((Focus-Sig) -like '*MenuItem*')) {
        try { [void]$sh.SendKeys('{ESC}') } catch {}
        Start-Sleep -Milliseconds 400
        return $false
    }
    for ($i = 0; $i -lt 40; $i++) {
        if ((Focus-Sig) -like '*Properties*') { break }
        [void]$sh.SendKeys('{DOWN}'); Start-Sleep -Milliseconds 250
    }
    if (-not ((Focus-Sig) -like '*Properties*')) {
        try { [void]$sh.SendKeys('{ESC}') } catch {}
        Start-Sleep -Milliseconds 400
        return $false
    }
    [void]$sh.SendKeys('{ENTER}'); Start-Sleep -Milliseconds 1500
    return ($null -ne (Find-PropertiesDialog))
}
function Focus-PropertiesDialog {
    # Focus-ownership gate without NativeWindowHandle (reading it throws
    # ArgumentException on just-opened sheets on this box): UIA SetFocus +
    # foreground-root-class proof. Returns $true only while a Properties
    # dialog both exists AND owns the foreground (root class #32770).
    $d = Find-PropertiesDialog
    if (-not $d) { return $false }
    try { $d.SetFocus() } catch {}
    Start-Sleep -Milliseconds 600
    if ($null -eq (Find-PropertiesDialog)) { return $false }
    return ([Win32]::RootClassOf([Win32]::GetForegroundWindow()) -eq '#32770')
}
function Enter-Context([string]$name, [scriptblock]$setup) {
    # Bounded setup retries for ENVIRONMENTAL preconditions only (foreground
    # or focus stolen by OS notifications). Never retries app assertions:
    # the block must verify live state and return $true only when verified.
    # A locked workstation aborts the whole run as environment-blocked.
    # Result is published via $script:ctxOk, NOT the pipeline: progress
    # echoes share the pipeline and would corrupt a returned bool (a retry
    # echo + $true arrives as Object[] and breaks [bool] conversion).
    $script:ctxOk = $false
    for ($a = 1; $a -le 3; $a++) {
        try {
            if (& $setup) {
                if ($a -gt 1) { echo "setup[$name] verified on attempt $a" }
                $script:ctxOk = $true
                return
            }
        } catch { echo "setup[$name] attempt $a error: $_" }
        if (Test-Locked) { throw 'ENVIRONMENT-BLOCKED: workstation locked mid-run; no app verdict possible.' }
        echo "setup[$name] attempt $a unverified; retrying..."
        Start-Sleep -Milliseconds 800
    }
    if (Test-Locked) { throw 'ENVIRONMENT-BLOCKED: workstation locked; no app verdict possible.' }
}

$app = $null; $npProc = $null
try {
    if (Test-Locked) { echo 'ENVIRONMENT-BLOCKED: workstation locked at startup.'; exit 2 }
    Check 'Everything running' ($null -ne (Get-Process -Name Everything -ErrorAction SilentlyContinue))
    & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'New-TestFixture.ps1') -Root $Fixture
    $deadline = (Get-Date).AddSeconds(60); $indexed = $false
    while ((Get-Date) -lt $deadline) {
        if (Es-Indexed 'invoice-final.pdf') { $indexed = $true; break }
        Start-Sleep -Milliseconds 1000
    }
    Check 'Everything indexed fixture' $indexed
    if (-not $indexed) { throw 'Fixture not indexed; aborting.' }

    Get-Process -Name 'SwiftLocate_Release','SwiftLocate_Dev','SwiftLocate' -ErrorAction SilentlyContinue | Stop-Process -Force
    Get-Process -Name Notepad -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 1
    Start-Process 'explorer.exe' -ArgumentList "`"$Fixture`""
    $shell = New-Object -ComObject Shell.Application
    $deadline = (Get-Date).AddSeconds(15); $win = $null
    $want = 'file:///' + ($Fixture.TrimEnd('\') -replace '\\', '/')
    while ((Get-Date) -lt $deadline) {
        foreach ($w in @($shell.Windows())) {
            try { if ($w.LocationURL.StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) { $win = $w; break } } catch {}
        }
        if ($win) { break }; Start-Sleep -Milliseconds 500
    }
    Check 'Explorer opened on fixture' ($null -ne $win)
    if (-not $win) { throw 'No Explorer on fixture.' }
    $hwnd = [IntPtr][long]$win.HWND
    $root = [Windows.Automation.AutomationElement]::FromHandle($hwnd)
    [void][Win32]::SetForegroundWindow($hwnd); Start-Sleep -Milliseconds 800

    $app = Start-Process -FilePath $AppExe -PassThru
    Start-Sleep -Seconds 2
    Check 'App running' (-not $app.HasExited)
    $sh = New-Object -ComObject WScript.Shell

    # ---------- A. FileList -> intercepted ----------
    if ($Include -contains 'A') {
    Check 'A setup: popup dismissed' (Dismiss-Popup $sh)
    Enter-Context 'A' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        return (Focus-ListItem $root)
    }
    $setupA = $script:ctxOk
    Check 'A setup: filelist context' $setupA (Focus-Sig)
    $canTypeA = $setupA -and (Confirm-Foreground $hwnd 'A')
    if ($canTypeA) { [void]$sh.SendKeys('i') }
    $p = Wait-Popup 10
    Check 'A: popup appeared' ($null -ne $p) (Fg-Sig)
    if ($p) {
        $qCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.QueryText')
        $qEl = $p.FindFirst([Windows.Automation.TreeScope]::Descendants, $qCond)
        $qt = if ($qEl) { Read-Text $qEl } else { '' }
        Check 'A: query shows typed char' ($qt -eq 'i') "got='$qt'"
        Shoot 'A-filelist'
    }
    Check 'A cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end A

    # ---------- B. AddressBar -> NOT intercepted, key passes through ----------
    if ($Include -contains 'B') {
    Enter-Context 'B' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        [void]$sh.SendKeys('%d'); Start-Sleep -Milliseconds 800
        return ((Focus-Sig) -like 'ControlType.Edit|TextBox|*Address Bar*')
    }
    $setupB = $script:ctxOk
    Check 'B setup: address bar focused' $setupB (Focus-Sig)
    $canTypeB = $setupB -and (Confirm-Foreground $hwnd 'B')
    if ($canTypeB) { [void]$sh.SendKeys('b') }
    Check 'B: no popup' (Test-NoPopup $AbsentSec) (Fg-Sig)
    $addrText = Read-Text (Get-Focused)
    Check 'B: keystroke passed through to address bar' ($addrText -like '*b*') "got='$addrText'"
    Shoot 'B-addressbar'
    [void]$sh.SendKeys('{ESC}'); Start-Sleep -Milliseconds 500
    Check 'B cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end B

    # ---------- C. SearchBox -> NOT intercepted, key passes through ----------
    if ($Include -contains 'C') {
    Enter-Context 'C' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        [void]$sh.SendKeys('^f'); Start-Sleep -Milliseconds 800
        return ((Focus-Sig) -like 'ControlType.Edit|TextBox|*Search *')
    }
    $setupC = $script:ctxOk
    Check 'C setup: search box focused' $setupC (Focus-Sig)
    $canTypeC = $setupC -and (Confirm-Foreground $hwnd 'C')
    if ($canTypeC) { [void]$sh.SendKeys('c') }
    Check 'C: no popup' (Test-NoPopup $AbsentSec) (Fg-Sig)
    $searchText = Read-Text (Get-Focused)
    Check 'C: keystroke passed through to search box' ($searchText -like '*c*') "got='$searchText'"
    Shoot 'C-searchbox'
    [void]$sh.SendKeys('{ESC}'); Start-Sleep -Milliseconds 800
    Check 'C cleanup: listitem refocused' (Focus-ListItem $root) (Focus-Sig)
    Check 'C cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end C

    # ---------- D. Rename -> NOT intercepted, key passes through ----------
    if ($Include -contains 'D') {
    Enter-Context 'D' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        if (-not (Focus-ListItem $root)) { return $false }
        [void]$sh.SendKeys('{F2}'); Start-Sleep -Milliseconds 800
        return ((Focus-Sig) -like '*UIRenameTextElement*')
    }
    $setupD = $script:ctxOk
    Check 'D setup: rename field focused' $setupD (Focus-Sig)
    $renameOrig = Read-Text (Get-Focused)
    $canTypeD = $setupD -and (Confirm-Foreground $hwnd 'D')
    if ($canTypeD) { [void]$sh.SendKeys('x') }
    Check 'D: no popup' (Test-NoPopup $AbsentSec) (Fg-Sig)
    $renameText = Read-Text (Get-Focused)
    Check 'D: keystroke passed through to rename' ($renameText -like '*x*') "got='$renameText'"
    Shoot 'D-rename'
    [void]$sh.SendKeys('{ESC}'); Start-Sleep -Milliseconds 800
    $gone = $null -eq $root.FindFirst([Windows.Automation.TreeScope]::Descendants,
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ClassNameProperty, 'UIRenameTextElement')))
    Check 'D: rename cancelled' $gone
    $still = $root.FindFirst([Windows.Automation.TreeScope]::Descendants,
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $renameOrig)))
    Check 'D: renamed item restored' ($null -ne $still) "name='$renameOrig'"
    Check 'D cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end D

    # ---------- E. Dialog -> NOT intercepted ----------
    if ($Include -contains 'E') {
    # Dialog existence (not foreground) is the stable signal: OS notifications
    # may steal foreground mid-case, which must not fail the safety property.
    Enter-Context 'E' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        # Dismiss stale menus/sessions first: Esc closes a context menu and
        # ends any stray session, and is a no-op otherwise.
        [void]$sh.SendKeys('{ESC}'); Start-Sleep -Milliseconds 500
        # Retries must not stack dialogs: close any pre-existing one first.
        $stale = Find-PropertiesDialog
        if ($stale) {
            try { $stale.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close() } catch {}
            Start-Sleep -Milliseconds 600
        }
        # Target the folder: its property sheet is in-proc Shell (no third-
        # party handlers). The PDF's sheet crashed its host twice, taking the
        # dialog with it - environmental, not app behavior.
        $fc = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, 'Empty Folder')
        $folderItem = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $fc)
        if (-not $folderItem) { return $false }
        try { $folderItem.SetFocus() } catch { return $false }
        Start-Sleep -Milliseconds 600
        [void]$sh.SendKeys('%{ENTER}'); Start-Sleep -Milliseconds 1500
        $d = Find-PropertiesDialog
        if (-not $d) {
            # Alt+Enter path failed (expected on this box - synthetic Alt
            # chords are inert). Same case, same dialog, real-keyboard menu
            # path instead. If Alt+Enter navigated INTO the folder (plain
            # Enter), back out first: Backspace passes through with no
            # session and Explorer climbs to the parent.
            [void]$sh.SendKeys('{BACKSPACE}'); Start-Sleep -Milliseconds 800
            if (-not (Restore-Explorer $hwnd)) { return $false }
            if (-not (Open-PropertiesViaMenu $sh $root)) { return $false }
        }
        return (Focus-PropertiesDialog)
    }
    $setupE = $script:ctxOk
    Check 'E setup: properties dialog open' $setupE
    if ($null -eq (Find-PropertiesDialog)) {
        echo '--- E diagnostics: top-level windows ---'
        $tc = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Window)
        foreach ($el in @([Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $tc))) {
            try { echo "  Class=$($el.Current.ClassName) Name=$($el.Current.Name)" } catch {}
        }
    }
    $eTyped = $false
    if (-not (Focus-PropertiesDialog)) {
        Check 'E: dialog owns keyboard at type time' $false 'dialog missing or foreground stolen during setup-to-type gap; typing skipped'
    } else {
        [void]$sh.SendKeys('e')
        $eTyped = $true
    }
    Check 'E: no popup' (Test-NoPopup $AbsentSec) (Fg-Sig)
    if ($eTyped) {
        $fgAfterTypeE = Fg-Sig
        if ($fgAfterTypeE -notlike '*#32770*') {
            Check 'E: foreground stolen at type instant - verdict withheld' $false $fgAfterTypeE
        }
        Check 'E: dialog still open (key went to dialog, not us)' ($null -ne (Find-PropertiesDialog)) (Fg-Sig)
    }
    Shoot 'E-dialog'
    $dlg2 = Find-PropertiesDialog
    if ($dlg2) {
        try {
            $wp = $dlg2.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern)
            $wp.Close()
        } catch { try { [void]$sh.SendKeys('{ESC}') } catch {} }
        Start-Sleep -Milliseconds 800
    }
    Check 'E cleanup: dialog closed' ($null -eq (Find-PropertiesDialog))
    Check 'E cleanup: explorer restored' (Restore-Explorer $hwnd)
    Check 'E cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end E

    # ---------- F. NavigationPane -> NOT intercepted ----------
    if ($Include -contains 'F') {
    Enter-Context 'F' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        if (-not (Focus-ListItem $root)) { return $false }
        for ($i = 0; $i -lt 6; $i++) {
            [void]$sh.SendKeys('{F6}'); Start-Sleep -Milliseconds 700
            if ((Focus-Sig) -like 'ControlType.Pane|SysTreeView32|100|*') { return $true }
        }
        return $false
    }
    $setupF = $script:ctxOk
    Check 'F setup: nav pane focused' $setupF (Focus-Sig)
    $canTypeF = $setupF -and (Confirm-Foreground $hwnd 'F')
    if ($canTypeF) { [void]$sh.SendKeys('f') }
    $fgAfterTypeF = Fg-Sig
    if ($canTypeF -and ($fgAfterTypeF -notlike '*CabinetWClass*')) {
        Check 'F: foreground stolen at type instant - verdict withheld' $false $fgAfterTypeF
    }
    Check 'F: no popup' (Test-NoPopup $AbsentSec) (Fg-Sig)
    $fgr = [Win32]::RootClassOf([Win32]::GetForegroundWindow())
    Check 'F: Explorer still foreground' ($fgr -eq 'CabinetWClass') "root=$fgr"
    Shoot 'F-navpane'
    Check 'F cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end F

    # ---------- G. Non-Explorer app -> NOT intercepted, key passes through ----------
    if ($Include -contains 'G') {
    $npProc = Start-Process notepad.exe -PassThru
    $npCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ClassNameProperty, 'Notepad')
    $deadline = (Get-Date).AddSeconds(12); $npEl = $null
    while ((Get-Date) -lt $deadline) {
        $npEl = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $npCond)
        if ($npEl) { break }; Start-Sleep -Milliseconds 500
    }
    Check 'G setup: notepad window found' ($null -ne $npEl)
    Enter-Context 'G-fg' {
        $nh = [IntPtr][int]$npEl.Current.NativeWindowHandle
        try { [void][Win32]::SetForegroundWindow($nh) } catch {}
        Start-Sleep -Milliseconds 800
        return ([Win32]::RootClassOf([Win32]::GetForegroundWindow()) -eq 'Notepad')
    }
    $setupG = $script:ctxOk
    Check 'G setup: notepad foreground' $setupG (Fg-Sig)
    # Clear residue from prior runs (Win11 Notepad survives Stop-Process):
    # scratch untitled doc, select-all + delete, then the real test char.
    [void]$sh.SendKeys('^a'); Start-Sleep -Milliseconds 300
    [void]$sh.SendKeys('{DEL}'); Start-Sleep -Milliseconds 300
    $canTypeG = $false
    if ($npEl) {
        $nhG = [IntPtr][int]$npEl.Current.NativeWindowHandle
        if ([Win32]::GetForegroundWindow() -ne $nhG) {
            try { [void][Win32]::SetForegroundWindow($nhG) } catch {}
            Start-Sleep -Milliseconds 700
        }
        $canTypeG = ([Win32]::GetForegroundWindow() -eq $nhG)
        if (-not $canTypeG) { Check 'G: notepad foreground before typing - keystroke withheld' $false (Fg-Sig) }
    } else {
        Check 'G: notepad handle known before typing - keystroke withheld' $false (Fg-Sig)
    }
    $canTypeG = $setupG -and $canTypeG
    if ($canTypeG) { [void]$sh.SendKeys('g') }
    Check 'G: no popup' (Test-NoPopup $AbsentSec) (Fg-Sig)
    $docCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Document)
    $doc = if ($npEl) { $npEl.FindFirst([Windows.Automation.TreeScope]::Descendants, $docCond) } else { $null }
    $docText = if ($doc) { Read-Text $doc } else { '' }
    Check 'G: keystroke passed through to notepad' ($docText -eq 'g') "got='$docText'"
    Shoot 'G-notepad'
    try { if ($npProc -and -not $npProc.HasExited) { Stop-Process -Id $npProc.Id -Force } } catch {}
    try { Get-Process -Name Notepad -ErrorAction SilentlyContinue | Stop-Process -Force } catch {}
    [void][Win32]::SetForegroundWindow($hwnd); Start-Sleep -Milliseconds 600
    Check 'G cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end G

    # ---------- H. Start menu (Unknown/unresolvable context) -> NOT intercepted ----------
    if ($Include -contains 'H') {
    # Keyboard-only by necessity: this machine's endpoint protection blocks
    # dynamic compilation of mouse_event P/Invoke, so the desktop-click variant
    # was replaced with the Start menu - equally unresolvable (XAML island,
    # no stable focus signature) and fully keyboard-driven.
    Enter-Context 'H' {
        [void][Win32]::SetForegroundWindow($hwnd); Start-Sleep -Milliseconds 400
        [void]$sh.SendKeys('^{ESC}'); Start-Sleep -Milliseconds 1200
        $r = [Win32]::RootClassOf([Win32]::GetForegroundWindow())
        return ($r -ne 'CabinetWClass' -and $r -ne 'ExploreWClass')
    }
    $setupH = $script:ctxOk
    Check 'H setup: start menu open' $setupH (Fg-Sig)
    $hRoot = [Win32]::RootClassOf([Win32]::GetForegroundWindow())
    $canTypeH = $setupH -and ([Win32]::RootClassOf([Win32]::GetForegroundWindow()) -eq $hRoot)
    if (-not $canTypeH) { Check 'H: start menu still foreground before typing - keystroke withheld' $false (Fg-Sig) }
    if ($canTypeH) { [void]$sh.SendKeys('h') }
    Check 'H: no popup (fail closed on unresolvable context)' (Test-NoPopup $AbsentSec) (Fg-Sig)
    $hRoot2 = [Win32]::RootClassOf([Win32]::GetForegroundWindow())
    Check 'H: start menu still open (key went to Start, not us)' ($hRoot2 -eq $hRoot) "root=$hRoot2"
    Shoot 'H-startmenu'
    [void]$sh.SendKeys('{ESC}'); Start-Sleep -Milliseconds 800
    $hBack = [Win32]::RootClassOf([Win32]::GetForegroundWindow())
    Check 'H: start menu closed' ($hBack -ne 'Windows.UI.Core.CoreWindow') "root=$hBack"
    Shoot 'H-startmenu'
    Check 'H cleanup: explorer restored' (Restore-Explorer $hwnd)
    Check 'H cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end H

    # ---------- I. Column header (strict, documented extra) -> NOT intercepted ----------
    if ($Include -contains 'I') {
    Enter-Context 'I' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        if (-not (Focus-ListItem $root)) { return $false }
        $hc = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ClassNameProperty, 'UIColumnHeader')
        $hd = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $hc)
        if ($hd) {
            try { $hd.SetFocus(); Start-Sleep -Milliseconds 600 } catch {}
            if ((Focus-Sig) -like '*UIColumnHeader*') { return $true }
        }
        for ($i = 0; $i -lt 6; $i++) {
            [void]$sh.SendKeys('{F6}'); Start-Sleep -Milliseconds 700
            if ((Focus-Sig) -like '*UIColumnHeader*') { return $true }
        }
        return $false
    }
    $setupI = $script:ctxOk
    Check 'I setup: column header focused' $setupI (Focus-Sig)
    $canTypeI = $setupI -and (Confirm-Foreground $hwnd 'I')
    if ($canTypeI) { [void]$sh.SendKeys('y') }
    $fgAfterTypeI = Fg-Sig
    if ($canTypeI -and ($fgAfterTypeI -notlike '*CabinetWClass*')) {
        Check 'I: foreground stolen at type instant - verdict withheld' $false $fgAfterTypeI
    }
    Check 'I: no popup (headers not eligible)' (Test-NoPopup $AbsentSec) (Fg-Sig)
    Shoot 'I-header'
    Check 'I cleanup: popup dismissed' (Dismiss-Popup $sh)
    } # end I
}
catch {
    if ("$_" -like '*ENVIRONMENT-BLOCKED*') {
        echo "ENVIRONMENT-BLOCKED: $_"
        echo '--- summary ---'
        echo 'Blocked: workstation locked; no app verdict.'
        exit 2
    }
    Check 'Script completed without exception' $false "$_"
}
finally {
    try { if ($npProc -and -not $npProc.HasExited) { Stop-Process -Id $npProc.Id -Force } } catch {}
    try { Get-Process -Name Notepad -ErrorAction SilentlyContinue | Stop-Process -Force } catch {}
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id -Force }
    try {
        $shell2 = New-Object -ComObject Shell.Application
        foreach ($w in @($shell2.Windows())) {
            try {
                if ($w.LocationURL.StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) { $w.Quit() }
            } catch {}
        }
    } catch {}
}

echo '--- summary ---'
$fail = @($checks | Where-Object { $_.Result -eq 'FAIL' }).Count
echo "Passed: $(@($checks | Where-Object { $_.Result -eq 'PASS' }).Count), Failed: $fail"
exit ([Math]::Min($fail, 1))
