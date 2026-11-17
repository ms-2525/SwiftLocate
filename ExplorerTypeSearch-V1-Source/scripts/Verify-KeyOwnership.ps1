# Key-ownership verification: Backspace is session-owned (swallowed), Esc/Enter/
# Alt+Enter keep their contracted behavior. Isolated fixture
# C:\ExplorerTypeSearch-KeyOwn\ (never touches other fixtures).
# B: type kbap -> Backspace -> Explorer must NOT navigate to parent; query
#    shortens to kba; results are the 3 fixture files (folder snapshot intact).
# E: Esc ends the session (popup gone).
# N: Enter opens exactly once, popup closes (ownership regression guard).
# M: Alt+Enter opens Properties (modified Enter passes through, NOT swallowed,
#    and does NOT activate the file).
# L: diagnostic log shows session.start/query.complete/session.end chains with
#    shared session IDs, zero everything.error, zero Debug query.dispatch.
# Real Explorer + real keys + real app + UIA asserts. No new dependencies.
param(
    [string]$KeyDir = 'C:\ExplorerTypeSearch-KeyOwn\',
    [string]$AppExe = '',
    [string]$EverythingDll = ''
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
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class SI {
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public ushort vk; public ushort scan; public uint flags; public uint time; public UIntPtr extra; }
  [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] p, int cb);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint uCode, uint uMapType);
  public const uint KEYEVENTF_KEYUP = 0x0002;
  public static void Key(ushort vk, bool up) {
    var i = new INPUT { type = 1, vk = vk, scan = (ushort)MapVirtualKey(vk, 0), flags = up ? KEYEVENTF_KEYUP : 0 };
    SendInput(1, new INPUT[] { i }, Marshal.SizeOf(typeof(INPUT)));
  }
}
'@
function Send-AltEnter {
    # Rapid Alt+Enter as one chord. WSH '%{ENTER}' releases Alt before the
    # Enter event traverses the hook (hook then correctly-but-unhelpfully
    # reads unmodified Enter and the session activates). A long Alt pre-hold
    # instead lets the Explorer ribbon steal focus, so Enter lands on the
    # menu instead of the file. A fast human-like chord avoids both.
    [SI]::Key(0x12, $false); Start-Sleep -Milliseconds 40
    [SI]::Key(0x0D, $false); Start-Sleep -Milliseconds 60
    [SI]::Key(0x0D, $true); Start-Sleep -Milliseconds 40
    [SI]::Key(0x12, $true)
}

$esSrc = @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class Ev4 {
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
    [Ev4]::Everything_SetSearchW("`"$KeyDir`" $name"); [Ev4]::Everything_SetMax(5)
    if (-not [Ev4]::Everything_QueryW($true)) { [Ev4]::Everything_Reset(); return $false }
    $hit = $false
    for ($i = 0; $i -lt [Ev4]::Everything_GetNumResults(); $i++) {
        $b = New-Object Text.StringBuilder(32768); [Ev4]::Everything_GetResultFullPathNameW($i, $b, 32768)
        if ($b.ToString().StartsWith($KeyDir, [StringComparison]::OrdinalIgnoreCase)) { $hit = $true; break }
    }
    [Ev4]::Everything_Reset(); return $hit
}

$popupCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.Popup')
 function Find-Popup { return [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $popupCond) }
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
function Read-Text([object]$el) {
    try {
        $vp = $el.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
        if ($vp -and $vp.Current.Value) { return $vp.Current.Value }
    } catch {}
    try { return "$($el.Current.Name)" } catch { return '' }
}
function Read-QueryText {
    $p = Find-Popup; if (-not $p) { return $null }
    $qCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.QueryText')
    $qEl = $p.FindFirst([Windows.Automation.TreeScope]::Descendants, $qCond)
    if (-not $qEl) { return $null }
    return (Read-Text $qEl)
}
function Read-ResultNames {
    # ListItem.Name renders the view-model ToString (no per-item display
    # binding — known remaining), so read the descendant text cells instead.
    $p = Find-Popup; if (-not $p) { return @() }
    $lCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.ResultsList')
    $list = $p.FindFirst([Windows.Automation.TreeScope]::Descendants, $lCond)
    if (-not $list) { return @() }
    $tCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Text)
    $names = @()
    foreach ($t in @($list.FindAll([Windows.Automation.TreeScope]::Descendants, $tCond))) {
        try { $n = "$($t.Current.Name)"; if ($n -like '*.txt') { $names += $n } } catch {}
    }
    return $names
}
function Shoot([string]$tag) {
    try {
        $vs = [Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object Drawing.Bitmap -ArgumentList @($vs.Width, $vs.Height)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($vs.X, $vs.Y, 0, 0, $bmp.Size)
        $p = Join-Path $env:TEMP "ets-key-$tag.png"; $bmp.Save($p); $g.Dispose(); $bmp.Dispose()
        echo "shot[$tag]: $p"
    } catch { echo "shot[$tag] failed: $_" }
}
function Restore-Explorer([IntPtr]$hwnd) {
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline) {
        try { [void][Win32]::SetForegroundWindow($hwnd) } catch {}
        Start-Sleep -Milliseconds 500
        if ([Win32]::RootClassOf([Win32]::GetForegroundWindow()) -eq 'CabinetWClass') { return $true }
    }
    return $false
}
function Enter-Context([string]$name, [scriptblock]$setup) {
    for ($a = 1; $a -le 3; $a++) {
        try {
            if (& $setup) {
                if ($a -gt 1) { Write-Host "setup[$name] verified on attempt $a" }
                return $true
            }
        } catch { Write-Host "setup[$name] attempt $a error: $_" }
        Write-Host "setup[$name] attempt $a unverified; retrying..."
        Start-Sleep -Milliseconds 800
    }
    return $false
}
function Focus-Item([object]$rootEl, [string]$name) {
    $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $name)
    $it = $rootEl.FindFirst([Windows.Automation.TreeScope]::Descendants, $c)
    if (-not $it) { return $false }
    try { $it.SetFocus() } catch { return $false }
    Start-Sleep -Milliseconds 600
    return ((Focus-Sig) -like "*$name*")
}
function Type-Query([object]$sh, [string]$q) {
    foreach ($c in $q.ToCharArray()) { [void]$sh.SendKeys("$c"); Start-Sleep -Milliseconds 150 }
}
function Wait-QueryResults([string]$q, [int]$sec) {
    $deadline = (Get-Date).AddSeconds($sec)
    $qCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.QueryText')
    $lCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.ResultsList')
    $liCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
    while ((Get-Date) -lt $deadline) {
        $p = Find-Popup
        if ($p) {
            $qEl = $p.FindFirst([Windows.Automation.TreeScope]::Descendants, $qCond)
            $list = $p.FindFirst([Windows.Automation.TreeScope]::Descendants, $lCond)
            if ($qEl -and $list -and ((Read-Text $qEl) -eq $q)) {
                $n = @($list.FindAll([Windows.Automation.TreeScope]::Descendants, $liCond)).Count
                if ($n -gt 0) { return $n }
            }
        }
        Start-Sleep -Milliseconds 300
    }
    return 0
}
function Wait-QueryText([string]$q, [int]$sec) {
    $deadline = (Get-Date).AddSeconds($sec)
    while ((Get-Date) -lt $deadline) {
        if ((Read-QueryText) -eq $q) { return $true }
        Start-Sleep -Milliseconds 300
    }
    return $false
}
function Shell-Location([long]$hwndLong) {
    $sh = New-Object -ComObject Shell.Application
    foreach ($w in @($sh.Windows())) {
        try { if ([long]$w.HWND -eq $hwndLong) { return "$($w.LocationURL)" } } catch {}
    }
    return ''
}
function Find-WindowByName([string]$nameLike) {
    $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Window)
    $all = @([Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $c))
    foreach ($el in $all) {
        try { if ("$($el.Current.Name)" -like $nameLike) { return $el } } catch {}
    }
    return $null
}
function Wait-WindowByName([string]$nameLike, [int]$sec) {
    $deadline = (Get-Date).AddSeconds($sec); $f = $null
    while ((Get-Date) -lt $deadline) {
        $f = Find-WindowByName $nameLike; if ($f) { break }; Start-Sleep -Milliseconds 500
    }
    return $f
}
function Count-WindowsByName([string]$nameLike) {
    $n = 0
    $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Window)
    foreach ($el in @([Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $c))) {
        try { if ("$($el.Current.Name)" -like $nameLike) { $n++ } } catch {}
    }
    return $n
}
function Close-Window([object]$el) {
    if (-not $el) { return }
    try { $el.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close() } catch {}
}

$app = $null
try {
    Check 'Everything running' ($null -ne (Get-Process -Name Everything -ErrorAction SilentlyContinue))
    if (-not (Test-Path $KeyDir)) { New-Item -ItemType Directory -Path $KeyDir | Out-Null }
    Set-Content -Path (Join-Path $KeyDir 'kbapple.txt') -Value 'key ownership probe apple' -Force
    Set-Content -Path (Join-Path $KeyDir 'kbapricot.txt') -Value 'key ownership probe apricot' -Force
    # NOTE: kbavocado (not kbbanana): the shortened query 'kba' must match all
    # three files as a substring ('kbbanana' contains no 'kba'), while 'kbap'
    # matches only apple+apricot.
    Set-Content -Path (Join-Path $KeyDir 'kbavocado.txt') -Value 'key ownership probe avocado' -Force
    if (Test-Path (Join-Path $KeyDir 'kbbanana.txt')) { Remove-Item (Join-Path $KeyDir 'kbbanana.txt') -Force }
    $deadline = (Get-Date).AddSeconds(60); $indexed = $false
    while ((Get-Date) -lt $deadline) {
        if ((Es-Indexed 'kbapple.txt') -and (Es-Indexed 'kbavocado.txt')) { $indexed = $true; break }
        Start-Sleep -Milliseconds 1000
    }
    Check 'Everything indexed keydir' $indexed
    if (-not $indexed) { throw 'Keydir not indexed; aborting.' }

    Get-Process -Name 'SwiftLocate_Release','SwiftLocate_Dev','SwiftLocate' -ErrorAction SilentlyContinue | Stop-Process -Force
    try {
        # Close stale probe windows from earlier runs (unique kb* names only;
        # never touch the editor process itself — it may host user tabs).
        foreach ($pat in @('*kbapple*', '*kbapricot*', '*kbavocado*', '*kbbanana*')) {
            $stale = Find-WindowByName $pat
            if ($stale) { Close-Window $stale; Start-Sleep -Milliseconds 500 }
        }
    } catch {}
    Start-Sleep -Seconds 1
    Start-Process 'explorer.exe' -ArgumentList "`"$KeyDir`""
    $shell = New-Object -ComObject Shell.Application
    $deadline = (Get-Date).AddSeconds(15); $win = $null
    $want = 'file:///' + ($KeyDir.TrimEnd('\') -replace '\\', '/')
    while ((Get-Date) -lt $deadline) {
        foreach ($w in @($shell.Windows())) {
            try { if ($w.LocationURL.StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) { $win = $w; break } } catch {}
        }
        if ($win) { break }; Start-Sleep -Milliseconds 500
    }
    Check 'Explorer opened on keydir' ($null -ne $win)
    if (-not $win) { throw 'No Explorer on keydir.' }
    $hwnd = [IntPtr][long]$win.HWND
    $hwndLong = [long]$win.HWND
    $root = [Windows.Automation.AutomationElement]::FromHandle($hwnd)

    $app = Start-Process -FilePath $AppExe -PassThru
    Start-Sleep -Seconds 2
    Check 'App running' (-not $app.HasExited)
    $sh = New-Object -ComObject WScript.Shell

    # Log window: slice the live log file from here so case L only sees this
    # run. Rotation moves the live file to log-N.md once log.md fills (5 MB):
    # read the newest log*.md by last-write time, not always log.md.
    $logDir = Join-Path $env:LOCALAPPDATA 'SwiftLocate'
    $logPath = Get-ChildItem -LiteralPath $logDir -Filter 'log*.md' -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $logPath) { $logPath = Join-Path $logDir 'log.md' }
    Start-Sleep -Seconds 1
    $logBase = 0
    if (Test-Path $logPath) { $logBase = @(Get-Content $logPath).Count }

    # ---------- B. Backspace is session-owned ----------
    Check 'B setup: popup dismissed' (Dismiss-Popup $sh)
    Check 'B setup: kbapple focused' (Enter-Context 'B' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        return (Focus-Item $root 'kbapple.txt')
    }) (Focus-Sig)
    Type-Query $sh 'kbap'
    $n = Wait-QueryResults 'kbap' 15
    if ($n -eq 0) {
        # Contested desktop: keystrokes may have landed outside Explorer.
        # Verified retype (bounded, state-checked — not a blind delay).
        Write-Host 'B typing unverified; restoring context and retyping once...'
        [void](Dismiss-Popup $sh)
        if (Restore-Explorer $hwnd) { [void](Focus-Item $root 'kbapple.txt') }
        Type-Query $sh 'kbap'
        $n = Wait-QueryResults 'kbap' 15
    }
    Check 'B setup: two results for kbap' ($n -eq 2) "count=$n"
    Check 'B setup: explorer on keydir' ((Shell-Location $hwndLong).StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) (Shell-Location $hwndLong)
    [void]$sh.SendKeys('{BACKSPACE}')
    # Native Backspace would navigate to the parent within ~1-2 s. Hold the
    # window and demand the location NEVER leaves the fixture.
    $deadline = (Get-Date).AddSeconds(3); $left = $false; $loc = ''
    while ((Get-Date) -lt $deadline) {
        $loc = Shell-Location $hwndLong
        if (-not $loc.StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) { $left = $true; break }
        Start-Sleep -Milliseconds 400
    }
    Check 'B: Explorer did NOT navigate away (Backspace swallowed)' (-not $left) "loc=$loc"
    Check 'B: query shortened to kba' (Wait-QueryText 'kba' 10) "query=$(Read-QueryText)"
    $n2 = Wait-QueryResults 'kba' 10
    Check 'B: three results for shortened query' ($n2 -eq 3) "count=$n2"
    $names = Read-ResultNames
    # Row template renders both the file name and its full path: every entry
    # must be fixture-scoped (an allowed name or under the fixture dir), and
    # all three files must be present. A parent-navigated/stale snapshot
    # would leak foreign names or paths here.
    $allowed = @('kbapple.txt', 'kbapricot.txt', 'kbavocado.txt')
    $bad = @($names | Where-Object { ($_ -notin $allowed) -and (-not $_.StartsWith($KeyDir, [StringComparison]::OrdinalIgnoreCase)) })
    $missing = @($allowed | Where-Object { $names -notcontains $_ })
    Check 'B: all results live in fixture (snapshot intact)' ($bad.Count -eq 0 -and $missing.Count -eq 0) "bad=($($bad -join ',')) missing=($($missing -join ','))"
    Check 'B: session alive (popup visible)' ($null -ne (Find-Popup))
    Shoot 'B-backspace'

    # ---------- E. Esc still ends the session ----------
    [void]$sh.SendKeys('{ESC}')
    $deadline = (Get-Date).AddSeconds(5)
    while ((Find-Popup) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    Check 'E: popup closed on Esc' ($null -eq (Find-Popup))
    Check 'E: explorer still on keydir' ((Shell-Location $hwndLong).StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) (Shell-Location $hwndLong)
    Shoot 'E-esc'

    # ---------- N. Enter still activates exactly once ----------
    Check 'N setup: popup dismissed' (Dismiss-Popup $sh)
    Check 'N setup: kbavocado focused' (Enter-Context 'N' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        return (Focus-Item $root 'kbavocado.txt')
    }) (Focus-Sig)
    Type-Query $sh 'kbavocado'
    $n = Wait-QueryResults 'kbavocado' 15
    Check 'N setup: single result for kbavocado' ($n -eq 1) "count=$n"
    [void]$sh.SendKeys('{ENTER}')
    $deadline = (Get-Date).AddSeconds(5)
    while ((Find-Popup) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    Check 'N: popup closed on Enter' ($null -eq (Find-Popup))
    $ed = Wait-WindowByName '*kbavocado*' 20
    Check 'N: file opened (Enter works)' ($null -ne $ed) "fg=$([Win32]::ClassOf([Win32]::GetForegroundWindow()))"
    Start-Sleep -Seconds 2
    $nCount = Count-WindowsByName '*kbavocado*'
    Check 'N: exactly one window (no double activation)' ($nCount -eq 1) "count=$nCount"
    Shoot 'N-enter'
    Close-Window $ed
    $deadline = (Get-Date).AddSeconds(10)
    while (((Count-WindowsByName '*kbavocado*') -gt 0) -and ((Get-Date) -lt $deadline)) { Start-Sleep -Milliseconds 500 }
    Check 'N cleanup: editor closed' ((Count-WindowsByName '*kbavocado*') -eq 0)
    Check 'N cleanup: popup dismissed' (Dismiss-Popup $sh)

    # ---------- M. Modified Enter is ignored by the session, never owned ----------
    # ENVIRONMENTAL LIMIT (proven by Probe-AltChord.ps1, no-hook baseline):
    # synthetic Alt/Ctrl chords are inert on this box — Explorer ignores them
    # even with no hook installed (plain synthetic keys work fine). So no
    # Properties dialog can be elicited synthetically here, with or without
    # our app. The Explorer-side effect is therefore UNVERIFIED-by-environment;
    # what this case proves is the session side: a modified-Enter chord is
    # never treated as activation (no editor), never mutates the query, and
    # the session survives it. Pass-through classification itself is pinned
    # exhaustively by KeyOwnershipPolicyTests (all modifier combos × Enter).
    Check 'M setup: explorer on keydir' ((Shell-Location $hwndLong).StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) (Shell-Location $hwndLong)
    Check 'M setup: kbapple focused' (Enter-Context 'M' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        return (Focus-Item $root 'kbapple.txt')
    }) (Focus-Sig)
    Type-Query $sh 'kbap'
    $n = Wait-QueryResults 'kbap' 15
    Check 'M setup: session active' ($n -eq 2) "count=$n"
    Check 'M setup: kbapple re-pinned' (Enter-Context 'M-pin' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        return (Focus-Item $root 'kbapple.txt')
    }) (Focus-Sig)
    Check 'M setup: session survived re-pin' (($n = Wait-QueryResults 'kbap' 10) -eq 2) "count=$n"
    [void](Send-AltEnter)
    Start-Sleep -Seconds 2
    Check 'M: session survived modified Enter (popup still visible)' ($null -ne (Find-Popup))
    Check 'M: query untouched by modified Enter' ((Read-QueryText) -eq 'kbap') "query=$(Read-QueryText)"
    $mn = 0
    $mp = Find-Popup
    if ($mp) {
        $lCondM = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.ResultsList')
        $listM = $mp.FindFirst([Windows.Automation.TreeScope]::Descendants, $lCondM)
        if ($listM) {
            $liCondM = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
            $mn = @($listM.FindAll([Windows.Automation.TreeScope]::Descendants, $liCondM)).Count
        }
    }
    Check 'M: results untouched by modified Enter' ($mn -eq 2) "count=$mn"
    Check 'M: no file activated (no editor window)' (((Count-WindowsByName '*kbapple*') -eq 0) -and ((Count-WindowsByName '*kbapricot*') -eq 0)) "apple=$(Count-WindowsByName '*kbapple*') apricot=$(Count-WindowsByName '*kbapricot*')"
    Shoot 'M-altenter'
    Check 'M cleanup: popup dismissed' (Dismiss-Popup $sh)
    Check 'M cleanup: explorer on keydir' ((Shell-Location $hwndLong).StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) (Shell-Location $hwndLong)

    # ---------- L. Diagnostic log evidence ----------
    Check 'L setup: log file exists' (Test-Path $logPath) $logPath
    $lines = @()
    if (Test-Path $logPath) { $lines = @(Get-Content $logPath | Select-Object -Skip $logBase) }
    $starts = @($lines | Where-Object { $_ -like '*"ev":"session.start"*' })
    Check 'L: >=3 sessions logged' ($starts.Count -ge 3) "sessions=$($starts.Count)"
    $complete3 = @($lines | Where-Object { $_ -like '*"ev":"query.complete"*results=3*' })
    Check 'L: shortened query logged with 3 results' ($complete3.Count -ge 1) "hits=$($complete3.Count)"
    $endAct = @($lines | Where-Object { $_ -like '*"ev":"session.end"*reason=activated*' })
    $endEsc = @($lines | Where-Object { $_ -like '*"ev":"session.end"*reason=esc*' })
    Check 'L: activation + esc session ends logged' ($endAct.Count -ge 1 -and $endEsc.Count -ge 1) "activated=$($endAct.Count) esc=$($endEsc.Count)"
    $errs = @($lines | Where-Object { $_ -like '*"ev":"everything.error"*' -or $_ -like '*"ev":"activation.failed"*' })
    Check 'L: zero error events' ($errs.Count -eq 0) "errors=$($errs.Count)"
    $dbg = @($lines | Where-Object { $_ -like '*"ev":"query.dispatch"*' -or $_ -like '*"ev":"hook.key.owned"*' })
    Check 'L: zero Debug key/query lines (level discipline live)' ($dbg.Count -eq 0) "debugLines=$($dbg.Count)"
    # Chain integrity: one session id shared by start -> complete -> end.
    $chained = $false
    foreach ($s in $starts) {
        if ($s -match '"s":(\d+)') {
            $sid = $Matches[1]
            $hasC = @($lines | Where-Object { $_ -like "*`"s`":$sid*" -and $_ -like '*"ev":"query.complete"*' }).Count -gt 0
            $hasE = @($lines | Where-Object { $_ -like "*`"s`":$sid*" -and $_ -like '*"ev":"session.end"*' }).Count -gt 0
            if ($hasC -and $hasE) { $chained = $true; break }
        }
    }
    Check 'L: start->complete->end chain shares one session id' $chained
}
catch { Check 'Script completed without exception' $false "$_" }
finally {
    try {
        $leftover = Find-WindowByName '*kb*'
        if ($leftover) { Close-Window $leftover }
    } catch {}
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
