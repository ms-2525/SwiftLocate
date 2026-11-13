# Activation verification: ENTER opens immediately (ENTER-001 fixed).
# Isolated fixture C:\ExplorerTypeSearch-Activate\ (never touches the shared one).
# F: file result -> opens in default app immediately, popup closes.
# S: suppression convergence -> focus starts on file X, typing moves BOTH the
#    popup and Explorer's native selection to folder Y (shared selection);
#    Enter must navigate to Y WITHOUT natively opening X (no Notepad).
# D: folder result -> same-window navigation, no duplicate Explorer window.
# Real Explorer + real keys + real app + UIA asserts. No new dependencies.
param(
    [string]$ActDir = 'C:\ExplorerTypeSearch-Activate\',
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
function Es-Indexed([string]$name) {
    [Ev4]::Everything_SetSearchW("`"$ActDir`" $name"); [Ev4]::Everything_SetMax(5)
    if (-not [Ev4]::Everything_QueryW($true)) { [Ev4]::Everything_Reset(); return $false }
    $hit = $false
    for ($i = 0; $i -lt [Ev4]::Everything_GetNumResults(); $i++) {
        $b = New-Object Text.StringBuilder(32768); [Ev4]::Everything_GetResultFullPathNameW($i, $b, 32768)
        if ($b.ToString().StartsWith($ActDir, [StringComparison]::OrdinalIgnoreCase)) { $hit = $true; break }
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
function Fg-Sig {
    $fg = [Win32]::GetForegroundWindow()
    return "fg=$([Win32]::ClassOf($fg)) root=$([Win32]::RootClassOf($fg))"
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
        $p = Join-Path $env:TEMP "ets-act-$tag.png"; $bmp.Save($p); $g.Dispose(); $bmp.Dispose()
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
    # State-based: popup query complete AND at least one result row present.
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
function Shell-Location([long]$hwndLong) {
    $sh = New-Object -ComObject Shell.Application
    foreach ($w in @($sh.Windows())) {
        try { if ([long]$w.HWND -eq $hwndLong) { return "$($w.LocationURL)" } } catch {}
    }
    return ''
}
function Shell-CountOn([string]$urlPrefix) {
    $n = 0
    $sh = New-Object -ComObject Shell.Application
    foreach ($w in @($sh.Windows())) {
        try { if ("$($w.LocationURL)".StartsWith($urlPrefix, [StringComparison]::OrdinalIgnoreCase)) { $n++ } } catch {}
    }
    return $n
}
function Find-WindowByName([string]$nameLike) {
    # Default-app-agnostic: this box opens .txt in Notepad++, not Notepad.
    # Match any top-level window whose title contains the probe filename.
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
    if (-not (Test-Path $ActDir)) { New-Item -ItemType Directory -Path $ActDir | Out-Null }
    Set-Content -Path (Join-Path $ActDir 'qzxnote.txt') -Value 'activation probe file' -Force
    Set-Content -Path (Join-Path $ActDir 'qzxother.txt') -Value 'suppression decoy file' -Force
    if (-not (Test-Path (Join-Path $ActDir 'qzxfolder'))) { New-Item -ItemType Directory -Path (Join-Path $ActDir 'qzxfolder') | Out-Null }
    $deadline = (Get-Date).AddSeconds(60); $indexed = $false
    while ((Get-Date) -lt $deadline) {
        if ((Es-Indexed 'qzxnote.txt') -and (Es-Indexed 'qzxfolder')) { $indexed = $true; break }
        Start-Sleep -Milliseconds 1000
    }
    Check 'Everything indexed actdir' $indexed
    if (-not $indexed) { throw 'Actdir not indexed; aborting.' }

    Get-Process -Name 'SwiftLocate_Release','SwiftLocate_Dev','SwiftLocate' -ErrorAction SilentlyContinue | Stop-Process -Force
    try {
        $staleEd = Find-WindowByName '*qzx*'
        if ($staleEd) { Close-Window $staleEd; Start-Sleep -Milliseconds 500 }
    } catch {}
    Start-Sleep -Seconds 1
    Start-Process 'explorer.exe' -ArgumentList "`"$ActDir`""
    $shell = New-Object -ComObject Shell.Application
    $deadline = (Get-Date).AddSeconds(15); $win = $null
    $want = 'file:///' + ($ActDir.TrimEnd('\') -replace '\\', '/')
    while ((Get-Date) -lt $deadline) {
        foreach ($w in @($shell.Windows())) {
            try { if ($w.LocationURL.StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) { $win = $w; break } } catch {}
        }
        if ($win) { break }; Start-Sleep -Milliseconds 500
    }
    Check 'Explorer opened on actdir' ($null -ne $win)
    if (-not $win) { throw 'No Explorer on actdir.' }
    $hwnd = [IntPtr][long]$win.HWND
    $hwndLong = [long]$win.HWND
    $root = [Windows.Automation.AutomationElement]::FromHandle($hwnd)

    $app = Start-Process -FilePath $AppExe -PassThru
    Start-Sleep -Seconds 2
    Check 'App running' (-not $app.HasExited)
    $sh = New-Object -ComObject WScript.Shell

    # ---------- F. File opens immediately ----------
    Check 'F setup: popup dismissed' (Dismiss-Popup $sh)
    Check 'F setup: qzxnote focused' (Enter-Context 'F' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        return (Focus-Item $root 'qzxnote.txt')
    }) (Focus-Sig)
    Type-Query $sh 'qzxnote'
    $n = Wait-QueryResults 'qzxnote' 15
    Check 'F setup: single result for qzxnote' ($n -eq 1) "count=$n"
    [void]$sh.SendKeys('{ENTER}')
    $deadline = (Get-Date).AddSeconds(5)
    while ((Find-Popup) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    Check 'F: popup closed on Enter' ($null -eq (Find-Popup))
    $ed = Wait-WindowByName '*qzxnote*' 20
    Check 'F: file opened immediately (editor with file)' ($null -ne $ed) (Fg-Sig)
    # Settle: cold-starting editors swap splash/main windows; evaluate once.
    Start-Sleep -Seconds 2
    $fCount = Count-WindowsByName '*qzxnote*'
    Check 'F: exactly one window showing the file' ($fCount -eq 1) "count=$fCount"
    Shoot 'F-file-open'
    # Close only the window WE opened (never kill the editor process: the
    # user may host their own tabs in it). Poll until it is really gone so
    # case S starts from a true zero baseline.
    Close-Window $ed
    $deadline = (Get-Date).AddSeconds(10)
    while (((Count-WindowsByName '*qzxnote*') -gt 0) -and ((Get-Date) -lt $deadline)) { Start-Sleep -Milliseconds 500 }
    Check 'F cleanup: editor window closed' ((Count-WindowsByName '*qzxnote*') -eq 0)
    Check 'F cleanup: popup dismissed' (Dismiss-Popup $sh)

    # ---------- S. Suppression convergence (shared selection) ----------
    # Focus starts on qzxother.txt (a FILE); typing mirrors the popup's top
    # pick into Explorer's native selection, so focus provably FOLLOWS to
    # qzxfolder. Unsuppressed Enter would natively open qzxother.txt instead.
    Check 'S setup: explorer on actdir' ((Shell-Location $hwndLong).StartsWith($want, [StringComparison]::OrdinalIgnoreCase)) (Shell-Location $hwndLong)
    Check 'S setup: no stale editor window' ($null -eq (Find-WindowByName '*qzx*')) 'baseline zero editor windows on probe files'
    Check 'S setup: qzxother focused' (Enter-Context 'S' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        return (Focus-Item $root 'qzxother.txt')
    }) (Focus-Sig)
    Type-Query $sh 'zxfolder'
    $n = Wait-QueryResults 'zxfolder' 15
    Check 'S setup: single result for zxfolder' ($n -eq 1) "count=$n"
    $fsig = Focus-Sig
    Check 'S setup: focus followed mirror to qzxfolder (shared selection)' ($fsig -like '*qzxfolder*') $fsig
    [void]$sh.SendKeys('{ENTER}')
    $navWant = $want + '/qzxfolder'
    $deadline = (Get-Date).AddSeconds(10); $loc = ''
    while ((Get-Date) -lt $deadline) {
        $loc = Shell-Location $hwndLong
        if ($loc.StartsWith($navWant, [StringComparison]::OrdinalIgnoreCase)) { break }
        Start-Sleep -Milliseconds 400
    }
    Check 'S: navigated to folder in same window' ($loc.StartsWith($navWant, [StringComparison]::OrdinalIgnoreCase)) "loc=$loc"
    Check 'S: popup closed on Enter' ($null -eq (Find-Popup))
    # A native Enter would cold-start the default editor on the decoy; hold
    # the full window so a late native open still fails the case.
    $deadline = (Get-Date).AddSeconds(12); $leak = $null
    while ((Get-Date) -lt $deadline) {
        $leak = Find-WindowByName '*qzxother*'; if ($leak) { break }; Start-Sleep -Milliseconds 500
    }
    Check 'S: decoy file NOT opened (Enter was suppressed)' ($null -eq $leak) (Fg-Sig)
    Shoot 'S-suppression'

    # ---------- D. Folder navigates same window, no duplicate ----------
    # S already navigated into qzxfolder; go back up to actdir first.
    Check 'D setup: back to actdir' (Enter-Context 'D-back' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        [void]$sh.SendKeys('{BACKSPACE}'); Start-Sleep -Milliseconds 1500
        $l = Shell-Location $hwndLong
        return ($l.StartsWith($want, [StringComparison]::OrdinalIgnoreCase) -and -not $l.StartsWith($navWant, [StringComparison]::OrdinalIgnoreCase))
    }) (Shell-Location $hwndLong)
    Check 'D setup: popup dismissed' (Dismiss-Popup $sh)
    Check 'D setup: qzxfolder focused' (Enter-Context 'D' {
        if (-not (Restore-Explorer $hwnd)) { return $false }
        return (Focus-Item $root 'qzxfolder')
    }) (Focus-Sig)
    $before = Shell-CountOn $navWant
    Type-Query $sh 'qzxfolder'
    $n = Wait-QueryResults 'qzxfolder' 15
    Check 'D setup: single result for qzxfolder' ($n -eq 1) "count=$n"
    [void]$sh.SendKeys('{ENTER}')
    $deadline = (Get-Date).AddSeconds(10); $loc = ''
    while ((Get-Date) -lt $deadline) {
        $loc = Shell-Location $hwndLong
        if ($loc.StartsWith($navWant, [StringComparison]::OrdinalIgnoreCase)) { break }
        Start-Sleep -Milliseconds 400
    }
    Check 'D: same window navigated to folder' ($loc.StartsWith($navWant, [StringComparison]::OrdinalIgnoreCase)) "loc=$loc"
    Check 'D: popup closed on Enter' ($null -eq (Find-Popup))
    Start-Sleep -Milliseconds 1000
    $after = Shell-CountOn $navWant
    Check 'D: no duplicate Explorer window' ($after -eq 1) "windows-on-target before=$before after=$after"
    Shoot 'D-folder-nav'
}
catch { Check 'Script completed without exception' $false "$_" }
finally {
    try {
        $leftover = Find-WindowByName '*qzx*'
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
