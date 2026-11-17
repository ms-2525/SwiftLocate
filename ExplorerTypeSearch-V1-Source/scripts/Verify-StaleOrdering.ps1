# Stale-ordering real-E2E: rapid type-ahead converges on the latest query and a
# folder switch rebinds the session. Isolated fixtures C:\ExplorerTypeSearch-Stale\
# and C:\ExplorerTypeSearch-StaleB\ (never touches other fixtures).
#
# HONEST SCOPE: the real Everything engine answers in milliseconds and cannot
# be forced into a deterministic older-completes-after-newer race on demand —
# WSH keystrokes are ~80ms apart while queries take ~ms. So this script proves
# the USER-VISIBLE consequences (final query shown is latest; results belong
# to latest; folder switch rebinds with folder-scoped results; no stray
# activation), while the EXACT race contract (B renders, late A rejected at
# post-await + render guards, cancellation invalidation, folder-variant) is
# proven deterministically in StaleOrderingTests against a gated fake at the
# production SearchOrchestrator boundary (same guards, same tracker, same logs).
#
# R1: rapid type-ahead 'soavocado' (80ms/char) -> final query shown is the full
#     string; exactly 1 result, folder-scoped; no editor window stray-opened.
# R2: retype sessions ('soban', 'socherry') each converge on their own latest.
# R3: folder rebind — session active in A, foreground B, type 'rebind' ->
#     popup shows 'rebind' with B-scoped results only; B never navigated away.
#     (Exercises the TDD S6 INACTIVE/rebind fix: HWND change ends the old
#     session instead of searching the abandoned folder.)
# R4: log window shows session chains, zero errors, zero Debug lines live.
# Real Explorer + real keys + real Everything + real app + UIA asserts.
param(
    [string]$StaleDir = 'C:\ExplorerTypeSearch-Stale\',
    [string]$StaleDirB = 'C:\ExplorerTypeSearch-StaleB\',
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
function Es-Indexed([string]$dir, [string]$name) {
    [Ev4]::Everything_SetSearchW("`"$dir`" $name"); [Ev4]::Everything_SetMax(5)
    if (-not [Ev4]::Everything_QueryW($true)) { [Ev4]::Everything_Reset(); return $false }
    $hit = $false
    for ($i = 0; $i -lt [Ev4]::Everything_GetNumResults(); $i++) {
        $b = New-Object Text.StringBuilder(32768); [Ev4]::Everything_GetResultFullPathNameW($i, $b, 32768)
        # Separator-anchored: the bare dir string is a prefix of the sibling
        # fixture ('...\Stale' vs '...\StaleB') — require the trailing '\'.
        if ($b.ToString().StartsWith($dir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { $hit = $true; break }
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
function Focus-Sig {
    try {
        $f = [Windows.Automation.AutomationElement]::FocusedElement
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
function Count-ResultRows {
    # One ListItem per result row. (Read-ResultNames returns text CELLS —
    # name + full path — so 2 cells per row; row count is the result count.)
    $p = Find-Popup; if (-not $p) { return 0 }
    $lCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.ResultsList')
    $list = $p.FindFirst([Windows.Automation.TreeScope]::Descendants, $lCond)
    if (-not $list) { return 0 }
    $liCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
    return @($list.FindAll([Windows.Automation.TreeScope]::Descendants, $liCond)).Count
}
function Shoot([string]$tag) {
    try {
        $vs = [Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object Drawing.Bitmap -ArgumentList @($vs.Width, $vs.Height)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($vs.X, $vs.Y, 0, 0, $bmp.Size)
        $p = Join-Path $env:TEMP "ets-stale-$tag.png"; $bmp.Save($p); $g.Dispose(); $bmp.Dispose()
        echo "shot[$tag]: $p"
    } catch { echo "shot[$tag] failed: $_" }
}
function Ensure-Foreground([IntPtr]$hwnd) {
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline) {
        try { [void][Win32]::SetForegroundWindow($hwnd) } catch {}
        Start-Sleep -Milliseconds 500
        if ([Win32]::GetForegroundWindow() -eq $hwnd) { return $true }
    }
    return ([Win32]::GetForegroundWindow() -eq $hwnd)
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
function Type-Fast([object]$sh, [string]$q) {
    # Rapid type-ahead: 80ms/char. Each keystroke dispatches a superseding
    # request; the final rendered state must be the LATEST query only.
    foreach ($c in $q.ToCharArray()) { [void]$sh.SendKeys("$c"); Start-Sleep -Milliseconds 80 }
}
function Wait-Query([string]$q, [int]$sec) {
    $deadline = (Get-Date).AddSeconds($sec)
    while ((Get-Date) -lt $deadline) {
        if ((Read-QueryText) -eq $q -and ((Read-ResultNames).Count -gt 0)) { return $true }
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
function Url-IsDir([string]$url, [string]$dir) {
    # Exact folder-URL equality (trailing-slash tolerant). NEVER prefix-match:
    # '...\ExplorerTypeSearch-Stale' is a string prefix of
    # '...\ExplorerTypeSearch-StaleB' and cross-binds the windows.
    $u = "$url".TrimEnd('/')
    $w = 'file:///' + ("$dir".TrimEnd('\') -replace '\\', '/')
    return $u.Equals($w, [StringComparison]::OrdinalIgnoreCase)
}
function Find-WindowByName([string]$nameLike) {
    $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Window)
    $all = @([Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $c))
    foreach ($el in $all) {
        try { if ("$($el.Current.Name)" -like $nameLike) { return $el } } catch {}
    }
    return $null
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
    foreach ($d in @($StaleDir, $StaleDirB)) {
        if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d | Out-Null }
    }
    # Fixture A: prefix-sharing names so every intermediate query is ambiguous
    # and only the FINAL query disambiguates (soavocado vs soapple/soapricot).
    Set-Content -Path (Join-Path $StaleDir 'soapple.txt') -Value 'stale probe apple' -Force
    Set-Content -Path (Join-Path $StaleDir 'soapricot.txt') -Value 'stale probe apricot' -Force
    Set-Content -Path (Join-Path $StaleDir 'soavocado.txt') -Value 'stale probe avocado' -Force
    Set-Content -Path (Join-Path $StaleDir 'sobanana.txt') -Value 'stale probe banana' -Force
    Set-Content -Path (Join-Path $StaleDir 'socherry.txt') -Value 'stale probe cherry' -Force
    # Fixture B: disjoint vocabulary so any A-result leaking into a B session
    # (or vice versa) is immediately visible by name.
    Set-Content -Path (Join-Path $StaleDirB 'rebindtarget.txt') -Value 'stale rebind target' -Force
    Set-Content -Path (Join-Path $StaleDirB 'rebindother.txt') -Value 'stale rebind other' -Force
    $deadline = (Get-Date).AddSeconds(60); $indexed = $false
    while ((Get-Date) -lt $deadline) {
        if ((Es-Indexed $StaleDir 'soavocado.txt') -and (Es-Indexed $StaleDirB 'rebindtarget.txt')) { $indexed = $true; break }
        Start-Sleep -Milliseconds 1000
    }
    Check 'Everything indexed both fixtures' $indexed
    if (-not $indexed) { throw 'Fixtures not indexed; aborting.' }

    Get-Process -Name 'SwiftLocate_Release','SwiftLocate_Dev','SwiftLocate' -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 1
    Start-Process 'explorer.exe' -ArgumentList "`"$StaleDir`""
    Start-Process 'explorer.exe' -ArgumentList "`"$StaleDirB`""
    $shell = New-Object -ComObject Shell.Application
    $deadline = (Get-Date).AddSeconds(20); $winA = $null; $winB = $null
    while ((Get-Date) -lt $deadline) {
        foreach ($w in @($shell.Windows())) {
            try {
                if (Url-IsDir $w.LocationURL $StaleDir) { $winA = $w }
                if (Url-IsDir $w.LocationURL $StaleDirB) { $winB = $w }
            } catch {}
        }
        if ($winA -and $winB) { break }; Start-Sleep -Milliseconds 500
    }
    Check 'Explorer opened on A' ($null -ne $winA)
    Check 'Explorer opened on B' ($null -ne $winB)
    if (-not $winA -or -not $winB) { throw 'Fixture windows missing.' }
    $hwndA = [IntPtr][long]$winA.HWND; $hwndLongA = [long]$winA.HWND
    $hwndB = [IntPtr][long]$winB.HWND; $hwndLongB = [long]$winB.HWND
    $rootA = [Windows.Automation.AutomationElement]::FromHandle($hwndA)
    $rootB = [Windows.Automation.AutomationElement]::FromHandle($hwndB)

    $app = Start-Process -FilePath $AppExe -PassThru
    Start-Sleep -Seconds 2
    Check 'App running' (-not $app.HasExited)
    $sh = New-Object -ComObject WScript.Shell

    # Rotation moves the live file to log-N.md once log.md fills (5 MB).
    # Read the newest log*.md by last-write time, not always log.md.
    $logDir = Join-Path $env:LOCALAPPDATA 'SwiftLocate'
    $logPath = Get-ChildItem -LiteralPath $logDir -Filter 'log*.md' -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $logPath) { $logPath = Join-Path $logDir 'log.md' }
    Start-Sleep -Seconds 1
    $logBase = 0
    if (Test-Path $logPath) { $logBase = @(Get-Content $logPath).Count }

    # ---------- R1. Rapid type-ahead converges on the latest query ----------
    $r1ok = Enter-Context 'R1' {
        if (-not (Ensure-Foreground $hwndA)) { return $false }
        if (-not (Dismiss-Popup $sh)) { return $false }
        if (-not (Focus-Item $rootA 'soapple.txt')) { return $false }
        Type-Fast $sh 'soavocado'
        return (Wait-Query 'soavocado' 15)
    }
    Check 'R1 setup: rapid type-ahead reached soavocado' $r1ok
    Check 'R1: final query is the latest' ((Read-QueryText) -eq 'soavocado') "query=$(Read-QueryText)"
    $r1names = @(Read-ResultNames)
    Check 'R1: exactly one result for the latest query' ((Count-ResultRows) -eq 1) "rows=$(Count-ResultRows)"
    Check 'R1: result is the latest query file' ($r1names -contains 'soavocado.txt') ($r1names -join ',')
    Check 'R1: no stale activation (no editor window)' ((Count-WindowsByName '*soavocado*') -eq 0) "wins=$(Count-WindowsByName '*soavocado*')"
    Check 'R1: explorer still on A' (Url-IsDir (Shell-Location $hwndLongA) $StaleDir) (Shell-Location $hwndLongA)
    Shoot 'R1-converged'
    Check 'R1 cleanup: popup dismissed' (Dismiss-Popup $sh)

    # ---------- R2. Retype sessions each converge ----------
    $r2ok = Enter-Context 'R2' {
        if (-not (Ensure-Foreground $hwndA)) { return $false }
        if (-not (Dismiss-Popup $sh)) { return $false }
        if (-not (Focus-Item $rootA 'sobanana.txt')) { return $false }
        Type-Fast $sh 'soban'
        return (Wait-Query 'soban' 15)
    }
    Check 'R2 setup: retype reached soban' $r2ok
    $r2names = @(Read-ResultNames)
    Check 'R2: exactly one result' ((Count-ResultRows) -eq 1) "rows=$(Count-ResultRows)"
    Check 'R2: result is sobanana' ($r2names -contains 'sobanana.txt') ($r2names -join ',')
    Shoot 'R2-retype'
    Check 'R2 cleanup: popup dismissed' (Dismiss-Popup $sh)

    # ---------- R3. Folder switch rebinds (TDD S6 INACTIVE/rebind) ----------
    $r3ok = Enter-Context 'R3' {
        # Start a live session in A first (old binding), then switch to B.
        if (-not (Ensure-Foreground $hwndA)) { return $false }
        if (-not (Dismiss-Popup $sh)) { return $false }
        if (-not (Focus-Item $rootA 'soapple.txt')) { return $false }
        Type-Fast $sh 'soa'
        if (-not (Wait-Query 'soa' 15)) { return $false }
        # Now move to B mid-session and type: must rebind, not keep
        # searching A. Focus an item so keystrokes land in B's file list.
        if (-not (Ensure-Foreground $hwndB)) { return $false }
        if (-not (Focus-Item $rootB 'rebindtarget.txt')) { return $false }
        Type-Fast $sh 'rebind'
        return (Wait-Query 'rebind' 15)
    }
    Check 'R3 setup: rebound session reached rebind in B' $r3ok
    Check 'R3: query is the B-session query' ((Read-QueryText) -eq 'rebind') "query=$(Read-QueryText)"
    $r3names = @(Read-ResultNames)
    Check 'R3: B results only (no A leakage)' (((Count-ResultRows) -eq 2) -and ($r3names -contains 'rebindtarget.txt') -and ($r3names -contains 'rebindother.txt') -and -not ($r3names -like 'so*')) "rows=$(Count-ResultRows) names=$($r3names -join ',')"
    Check 'R3: B window never navigated away' (Url-IsDir (Shell-Location $hwndLongB) $StaleDirB) (Shell-Location $hwndLongB)
    Shoot 'R3-rebound'
    Check 'R3 cleanup: popup dismissed' (Dismiss-Popup $sh)

    # ---------- R4. Log evidence ----------
    Check 'R4 setup: log file exists' (Test-Path $logPath) $logPath
    $lines = @()
    if (Test-Path $logPath) { $lines = @(Get-Content $logPath | Select-Object -Skip $logBase) }
    $starts = @($lines | Where-Object { $_ -like '*"ev":"session.start"*' })
    Check 'R4: sessions logged' ($starts.Count -ge 3) "sessions=$($starts.Count)"
    $complete = @($lines | Where-Object { $_ -like '*"ev":"query.complete"*' })
    Check 'R4: query completions logged' ($complete.Count -ge 3) "completes=$($complete.Count)"
    $errs = @($lines | Where-Object { $_ -like '*"ev":"everything.error"*' -or $_ -like '*"ev":"activation.failed"*' })
    Check 'R4: zero error events' ($errs.Count -eq 0) "errors=$($errs.Count)"
    $dbg = @($lines | Where-Object { $_ -like '*"ev":"query.dispatch"*' -or $_ -like '*"ev":"hook.key.owned"*' -or $_ -like '*"ev":"result.stale"*' -or $_ -like '*"ev":"query.cancelled"*' })
    Check 'R4: zero Debug lines live (level discipline)' ($dbg.Count -eq 0) "debugLines=$($dbg.Count)"
    $chained = $false
    foreach ($s in $starts) {
        if ($s -match '"s":(\d+)') {
            $sid = $Matches[1]
            $hasC = @($lines | Where-Object { $_ -like "*`"s`":$sid*" -and $_ -like '*"ev":"query.complete"*' }).Count -gt 0
            $hasE = @($lines | Where-Object { $_ -like "*`"s`":$sid*" -and $_ -like '*"ev":"session.end"*' }).Count -gt 0
            if ($hasC -and $hasE) { $chained = $true; break }
        }
    }
    Check 'R4: start->complete->end chain shares one session id' $chained
    # Rebind chain: a context-ended session must exist (R3's old A session).
    $ctxEnd = @($lines | Where-Object { $_ -like '*"ev":"session.end"*reason=context*' })
    Check 'R4: context end logged (rebind invalidation)' ($ctxEnd.Count -ge 1) "contextEnds=$($ctxEnd.Count)"
}
catch { Check 'Script completed without exception' $false "$_" }
finally {
    try {
        foreach ($pat in @('*soapple*', '*soavocado*', '*sobanana*', '*rebindtarget*')) {
            $stale = Find-WindowByName $pat
            if ($stale) { Close-Window $stale }
        }
    } catch {}
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id -Force }
    try {
        $shell2 = New-Object -ComObject Shell.Application
        foreach ($w in @($shell2.Windows())) {
            try {
                if ((Url-IsDir $w.LocationURL $StaleDir) -or (Url-IsDir $w.LocationURL $StaleDirB)) { $w.Quit() }
            } catch {}
        }
    } catch {}
}

echo '--- summary ---'
$fail = @($checks | Where-Object { $_.Result -eq 'FAIL' }).Count
echo "Passed: $(@($checks | Where-Object { $_.Result -eq 'PASS' }).Count), Failed: $fail"
exit ([Math]::Min($fail, 1))
