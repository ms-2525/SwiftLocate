# Vertical-slice verification: real Explorer + real keys + real Everything + real popup.
# Run in Windows PowerShell 5.1 (STA, UIAutomationClient available). No new dependencies.
# Exit code 0 = all checks passed, 1 = failure. Always cleans up app + fixture Explorer.
param(
    [string]$Fixture = 'C:\ExplorerTypeSearch-Test\',
    [string]$Query = 'invoice',
    [string]$AppExe = '',
    [string]$EverythingDll = '',
    [int]$TimeoutSec = 20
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
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder b, int n);
  public static string ClassOf(IntPtr h) { var b = new StringBuilder(256); GetClassName(h, b, 256); return b.ToString(); }
}
'@
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing

$esSrc = @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class Ev2 {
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
    [Ev2]::Everything_SetSearchW("`"$Fixture`" $name"); [Ev2]::Everything_SetMax(5)
    if (-not [Ev2]::Everything_QueryW($true)) { [Ev2]::Everything_Reset(); return $false }
    $hit = $false
    for ($i = 0; $i -lt [Ev2]::Everything_GetNumResults(); $i++) {
        $b = New-Object Text.StringBuilder(32768); [Ev2]::Everything_GetResultFullPathNameW($i, $b, 32768)
        if ($b.ToString().StartsWith($Fixture, [StringComparison]::OrdinalIgnoreCase)) { $hit = $true; break }
    }
    [Ev2]::Everything_Reset(); return $hit
}

$app = $null
try {
    Check 'Everything running' ($null -ne (Get-Process -Name Everything -ErrorAction SilentlyContinue))
    & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'New-TestFixture.ps1') -Root $Fixture

    # State-based wait: Everything must index the sentinel before we proceed.
    $deadline = (Get-Date).AddSeconds(60); $indexed = $false
    while ((Get-Date) -lt $deadline) {
        if (Es-Indexed 'invoice-final.pdf') { $indexed = $true; break }
        Start-Sleep -Milliseconds 1000
    }
    Check 'Everything indexed fixture' $indexed
    if (-not $indexed) { throw 'Fixture not indexed; aborting slice.' }

    Get-Process -Name 'SwiftLocate_Release','SwiftLocate_Dev','SwiftLocate' -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 1
    Start-Process 'explorer.exe' -ArgumentList "`"$Fixture`""

    # Wait for the Shell window on our fixture, then foreground it.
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
    [void][Win32]::SetForegroundWindow($hwnd); Start-Sleep -Milliseconds 800
    Check 'Explorer is foreground CabinetWClass' (([Win32]::ClassOf([Win32]::GetForegroundWindow())) -eq 'CabinetWClass') ([Win32]::ClassOf([Win32]::GetForegroundWindow()))

    $app = Start-Process -FilePath $AppExe -PassThru
    Start-Sleep -Seconds 2
    Check 'App running' (-not $app.HasExited)

    # Real keyboard input into the real foreground Explorer window.
    [void][Win32]::SetForegroundWindow($hwnd); Start-Sleep -Milliseconds 500
    $sh = New-Object -ComObject WScript.Shell
    foreach ($c in $Query.ToCharArray()) {
        $k = if ('+^%~(){}[]'.Contains($c)) { "{$c}" } else { "$c" }
        [void]$sh.SendKeys($k); Start-Sleep -Milliseconds 150
    }

    $popupId = 'ExplorerTypeSearch.Popup'
    $deadline = (Get-Date).AddSeconds($TimeoutSec); $popup = $null
    $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, $popupId)
    while ((Get-Date) -lt $deadline) {
        $popup = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $cond)
        if ($popup) { break }; Start-Sleep -Milliseconds 500
    }
    Check 'Popup appeared' ($null -ne $popup)
    if (-not $popup) { throw 'Popup never appeared.' }

    $qCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.QueryText')
    $qEl = $popup.FindFirst([Windows.Automation.TreeScope]::Descendants, $qCond)
    $qText = if ($qEl) { "$($qEl.GetCurrentPropertyValue([Windows.Automation.AutomationElement]::NameProperty))" } else { '' }
    Check 'Query text matches' ($qText -eq $Query) "got='$qText'"

    $sCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.Status')
    $sEl = $popup.FindFirst([Windows.Automation.TreeScope]::Descendants, $sCond)
    $sText = if ($sEl) { "$($sEl.GetCurrentPropertyValue([Windows.Automation.AutomationElement]::NameProperty))" } else { '<missing>' }
    Check 'No search error shown' ($sText -notlike '*error*') "status='$sText'"

    $lCond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, 'ExplorerTypeSearch.ResultsList')
    $list = $popup.FindFirst([Windows.Automation.TreeScope]::Descendants, $lCond)
    Check 'ResultsList found' ($null -ne $list)
    $items = @()
    if ($list) {
        $itemCond = New-Object Windows.Automation.PropertyCondition(
            [Windows.Automation.AutomationElement]::ControlTypeProperty,
            [Windows.Automation.ControlType]::ListItem)
        $items = @($list.FindAll([Windows.Automation.TreeScope]::Descendants, $itemCond))
    }
    Check 'Results non-empty' ($items.Count -gt 0) "count=$($items.Count)"
    if ($items.Count -eq 0 -and $list) {
        echo '--- UIA subtree under ResultsList (first 40) ---'
        $all = @($list.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition))
        $all | Select-Object -First 40 | ForEach-Object {
            $ct = try { $_.Current.ControlType.ProgrammaticName } catch { '?' }
            $nm = try { "$($_.GetCurrentPropertyValue([Windows.Automation.AutomationElement]::NameProperty))" } catch { '?' }
            echo "  $ct :: $nm"
        }
    }

    $texts = @($popup.FindAll([Windows.Automation.TreeScope]::Descendants,
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Text))))
    $hit = @($texts | Where-Object {
        "$($_.GetCurrentPropertyValue([Windows.Automation.AutomationElement]::NameProperty))" -like '*invoice*' })
    Check 'Result mentions invoice' ($hit.Count -gt 0) "matches=$($hit.Count)"

    # Evidence screenshot of the popup region.
    try {
        $r = $popup.Current.BoundingRectangle
        echo "popup rect: X=$([int]$r.X) Y=$([int]$r.Y) W=$([int]$r.Width) H=$([int]$r.Height) offscreen=$($popup.Current.IsOffscreen)"
        $capW = [int]$r.Width + 40; $capH = [int]$r.Height + 40
        $srcX = [int]$r.X - 20; $srcY = [int]$r.Y - 20
        $bmp = New-Object Drawing.Bitmap -ArgumentList @($capW, $capH)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($srcX, $srcY, 0, 0, $bmp.Size)
        $shot = Join-Path $env:TEMP 'ets-slice-popup.png'; $bmp.Save($shot); $g.Dispose(); $bmp.Dispose()
        Check 'Screenshot captured' (Test-Path $shot) $shot
        Add-Type -AssemblyName System.Windows.Forms
        $vs = [Windows.Forms.SystemInformation]::VirtualScreen
        $full = New-Object Drawing.Bitmap -ArgumentList @($vs.Width, $vs.Height)
        $g2 = [Drawing.Graphics]::FromImage($full)
        $g2.CopyFromScreen($vs.X, $vs.Y, 0, 0, $full.Size)
        $shotFull = Join-Path $env:TEMP 'ets-slice-full.png'; $full.Save($shotFull); $g2.Dispose(); $full.Dispose()
        echo "full screenshot: $shotFull"

        # Objective visual assertions on real pixels (no new dependencies).
        $vs = [Windows.Forms.SystemInformation]::VirtualScreen
        $onScreen = ([int]$r.X -ge $vs.X) -and ([int]$r.Y -ge $vs.Y) -and
            (([int]$r.X + [int]$r.Width) -le ($vs.X + $vs.Width)) -and
            (([int]$r.Y + [int]$r.Height) -le ($vs.Y + $vs.Height))
        Check 'Popup rect within virtual screen' $onScreen "rect=$([int]$r.X),$([int]$r.Y) $([int]$r.Width)x$([int]$r.Height) vscreen=$($vs.X),$($vs.Y) $($vs.Width)x$($vs.Height)"
        try {
            $img = [Drawing.Bitmap]::FromFile($shotFull)
            $x0 = [Math]::Max(0, [int]$r.X - $vs.X); $y0 = [Math]::Max(0, [int]$r.Y - $vs.Y)
            $cw = [Math]::Min([int]$r.Width, $img.Width - $x0); $ch = [Math]::Min([int]$r.Height, $img.Height - $y0)
            $light = 0; $n = 0; $sum = 0; $sum2 = 0
            for ($yy = $y0; $yy -lt ($y0 + $ch); $yy += 6) {
                for ($xx = $x0; $xx -lt ($x0 + $cw); $xx += 6) {
                    $px = $img.GetPixel($xx, $yy)
                    $br = ($px.R + $px.G + $px.B) / 3
                    $n++; $sum += $br; $sum2 += $br * $br
                    if ($br -gt 200) { $light++ }
                }
            }
            $img.Dispose()
            $frac = if ($n -gt 0) { $light / $n } else { 0 }
            $mean = if ($n -gt 0) { $sum / $n } else { 0 }
            $sd = if ($n -gt 0) { [Math]::Sqrt([Math]::Max(0, $sum2 / $n - $mean * $mean)) } else { 0 }
            echo "popup pixels: light-fraction=$([Math]::Round($frac, 3)) mean=$([Math]::Round($mean, 1)) sd=$([Math]::Round($sd, 1)) samples=$n"
            # Light popup (#F7F8FA) on dark Explorer: mostly light, non-uniform (text/icons).
            Check 'Popup visibly rendered (pixel analysis)' ($frac -gt 0.25 -and $frac -lt 0.995 -and $sd -gt 8) "light=$([Math]::Round($frac,3)) sd=$([Math]::Round($sd,1))"
        } catch { Check 'Popup visibly rendered (pixel analysis)' $false "$_" }
    } catch { Check 'Screenshot captured' $false "$_" }

    [void]$sh.SendKeys('{ESC}'); Start-Sleep -Seconds 1
    $gone = $null -eq [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $cond)
    Check 'Popup dismissed on Esc' $gone
}
catch { Check 'Script completed without exception' $false "$_" }
finally {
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
