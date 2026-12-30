<#
Drives the real app window through accessibility controls and saves screenshots.
Uses a temporary settings folder and leaves Vantage alone. Exit Keyboard Light first, and build with -c Release.
  -Exe    test another copy, such as the one from Package.ps1
  -Mouse  also test clicking and dragging. Waits for 20 idle seconds, then moves the real cursor;
          stops if you touch the mouse, and puts the cursor back.
#>
param([switch]$Mouse, [string]$Exe = (Join-Path $PSScriptRoot '..\src\KeyboardLight.App\bin\Release\net10.0-windows\KeyboardLight.exe'), [string]$Out = (Join-Path $env:TEMP 'KeyboardLight-test'))
$ErrorActionPreference = 'Stop'
if (Get-Process KeyboardLight -ErrorAction SilentlyContinue) { throw 'Exit Keyboard Light first.' }
New-Item -ItemType Directory -Force $Out | Out-Null
$data = Join-Path $Out ([guid]::NewGuid().ToString('N'))
$env:KEYBOARDLIGHT_DATA = $data
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type 'using System;using System.Runtime.InteropServices;public class W{[DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr d,uint f);[DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);[DllImport("user32.dll")]public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);[DllImport("user32.dll")]public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int t,bool r);[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);[DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);[DllImport("user32.dll")]public static extern bool GetCursorPos(out P p);[DllImport("user32.dll")]public static extern void mouse_event(uint f,int x,int y,int d,IntPtr e);[DllImport("user32.dll")]public static extern void keybd_event(byte k,byte s,uint f,IntPtr e);[DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();[DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);[DllImport("user32.dll")]static extern bool GetLastInputInfo(ref I i);public struct I{public uint S,T;}public static double Idle(){var i=new I{S=8};GetLastInputInfo(ref i);return unchecked((uint)Environment.TickCount-i.T)/1000.0;}public struct P{public int X,Y;}public struct R{public int L,T,Rt,B;}}'
[void][W]::SetThreadDpiAwarenessContext([IntPtr]-4) # per monitor, like the app
$script:failed = 0
function Check($name, $ok) { if (-not $ok) { $script:failed++ }; "$(if ($ok) {'ok  '} else {'FAIL'}) $name" }
function Find($name, $type) {
    $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $name)
    if ($type) { $c = New-Object Windows.Automation.AndCondition($c, (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::$type))) }
    $win.FindFirst('Descendants', $c)
}
function Need($name, $type) { $e = Find $name $type; if (-not $e) { throw "Control not found: $name" }; $e }
function Click($name) { (Need $name 'Button').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 250 }
function Pick($name) { (Need $name 'ListItem').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 250 }
function Slide($name, $v) { (Need $name 'Slider').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue($v); Start-Sleep -Milliseconds 100 }
function Toggle($name) { (Need $name 'CheckBox').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 250 }
function Saved { Start-Sleep -Milliseconds 900; Get-Content (Join-Path $data 'settings.json') -Raw -Encoding utf8 | ConvertFrom-Json }
function Shot($n) {
    $r = New-Object W+R; [void][W]::GetWindowRect($h, [ref]$r)
    $b = New-Object Drawing.Bitmap ($r.Rt - $r.L), ($r.B - $r.T); $g = [Drawing.Graphics]::FromImage($b); $d = $g.GetHdc()
    [void][W]::PrintWindow($h, $d, 2); $g.ReleaseHdc($d); $b.Save((Join-Path $Out "$n.png")); $g.Dispose(); $b.Dispose()
}

function Open-App {
    $script:p = Start-Process $exe '--keep-vantage' -PassThru
    for ($i = 0; $i -lt 80 -and $p.MainWindowHandle -eq 0; $i++) { Start-Sleep -Milliseconds 125; $p.Refresh() }
    $script:h = $p.MainWindowHandle
    $script:win = [Windows.Automation.AutomationElement]::FromHandle($h)
}
function Quit-App { Start-Process $exe '--quit' -Wait; $p.WaitForExit(8000) }
function Set-Text($name, $v) { $e = Need $name 'Edit'; $e.SetFocus(); $e.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($v); Start-Sleep -Milliseconds 100 }

# Real mouse input. Every step checks that our window is in front and nobody else moved the cursor.
function At($e, $fx = 0.5, $fy = 0.5) { $b = $e.Current.BoundingRectangle; ,@([int]($b.X + $b.Width * $fx), [int]($b.Y + $b.Height * $fy)) }
function MoveTo($pt) {
    $c = New-Object W+P; [void][W]::GetCursorPos([ref]$c)
    if ($script:expect -and ([math]::Abs($c.X - $expect[0]) -gt 3 -or [math]::Abs($c.Y - $expect[1]) -gt 3)) { throw 'Mouse was moved by someone else; stopping.' }
    $q = 0; [void][W]::GetWindowThreadProcessId([W]::GetForegroundWindow(), [ref]$q)
    if ($q -ne $p.Id) { throw 'The app is not in front; stopping.' }
    [void][W]::SetCursorPos($pt[0], $pt[1]); $script:expect = $pt; Start-Sleep -Milliseconds 40
}
function Press { [W]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Release { [W]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 150 }
function ClickAt($pt) { MoveTo $pt; Press; Release }
function DragTo($a, $b) { MoveTo $a; Press; 1..5 | ForEach-Object { MoveTo @([int]($a[0] + ($b[0] - $a[0]) * $_ / 5), [int]($a[1] + ($b[1] - $a[1]) * $_ / 5)) }; Release }
function Popup-Edit {
    [Windows.Automation.AutomationElement]::RootElement.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)),
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, 'Hex color')))))
}

# The keyboard canvas has no automation element, so key positions come from its frame and known geometry.
function Test-Mouse {
    $script:expect = $null
    for ($i = 0; [W]::Idle() -lt 20; $i++) { if ($i -ge 60) { 'skip mouse tests: the computer is in use'; return }; Start-Sleep 1 }
    $home_ = New-Object W+P; [void][W]::GetCursorPos([ref]$home_)
    try {
        $c = Need 'Undo' 'Button'; $wall = (Need 'All' 'Button').Current.BoundingRectangle; $about = (Need 'Design name' 'Edit').Current.BoundingRectangle
        $r = New-Object W+R; [void][W]::GetWindowRect($h, [ref]$r)
        $right = $c.Current.BoundingRectangle; $del = (Need 'Delete' 'Button').Current.BoundingRectangle
        # Board frame: from the name box's left to Delete's right, between the caption and the panel above the group buttons.
        $l = $about.X; $w = $del.Right - $l; $t = $about.Bottom + 35; $bh = $wall.Y - 28 - $t
        $u = [math]::Min($w / 21, $bh / 9); $x0 = $l + ($w - 21 * $u) / 2 + $u; $y0 = $t + ($bh - 9 * $u) / 2 + $u
        function KeyPt($kx, $ky) { ,@([int]($x0 + $kx * $u), [int]($y0 + $ky * $u)) }
        function Count-Selected { $win.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Text))) | ForEach-Object { if ($_.Current.Name -match '^(\d+) keys? selected') { [int]$Matches[1] } } }

        ClickAt (KeyPt 2 2.5); Check 'click selects one key' ((Count-Selected) -eq 1)
        DragTo (KeyPt 1.6 2.3) (KeyPt 4.3 2.7); Check 'dragging a box selects Q, W and E' ((Count-Selected) -eq 3)
        [W]::keybd_event(0x11, 0, 0, [IntPtr]::Zero)
        try { ClickAt (KeyPt 8 5.5) } finally { [W]::keybd_event(0x11, 0, 2, [IntPtr]::Zero) }
        Check 'Ctrl+click adds a key' ((Count-Selected) -eq 4)
        DragTo (KeyPt 1.6 2.3) @(($r.L + 60), ($r.B + 40)); Check 'releasing outside the window is safe' ((Count-Selected) -gt 3)

        ClickAt (At (Need 'Key color' 'Button')); $e = Popup-Edit; Check 'picker opens by click' ($null -ne $e)
        $eb = $e.Current.BoundingRectangle; $sx = [int]$eb.X; $sy = [int]($eb.Y - 42 - 200)
        DragTo @(($sx + 20), ($sy + 20)) @(($sx + 150), ($sy + 60))
        $hex = (Popup-Edit).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
        Check "dragging in the picker sets a color ($hex)" ($hex -ne '#FFFFFF' -and @((Saved).Designs[-1].Keys.PSObject.Properties.Value.Color) -contains $hex)
        ClickAt (KeyPt 13 6.5); Start-Sleep -Milliseconds 300; $e = Popup-Edit
        Check 'an outside click closes the picker after dragging' ($null -eq $e -or $e.Current.IsOffscreen)

        ClickAt (At (Need 'Design name' 'Edit') 0.8); Set-Text 'Design name' 'Named by mouse'
        ClickAt (At (Need 'Rain' 'ListItem'))
        $s = Saved
        Check 'clicking a pattern while renaming does both' ($s.Active -eq 'rain' -and $s.Designs[-1].Name -eq 'Named by mouse')
        Click 'Settings'; ClickAt (At (Need 'Rain' 'ListItem')); Check 'clicking the current pattern leaves Settings' ($null -ne (Find 'Speed' 'Slider'))
    }
    catch { if ("$_" -match 'stopping') { "skip rest of mouse tests: $_" } else { throw } }
    finally { [W]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); [void][W]::SetCursorPos($home_.X, $home_.Y) }
}

try {
    Open-App
    Start-Sleep 2; Shot 'effect'

    Pick 'Aurora'; Slide 'Speed' 2; Start-Sleep 1; Shot 'aurora'
    $s = Saved
    Check 'pattern and speed are saved' ($s.Active -eq 'aurora' -and $s.Looks.aurora.Speed -eq 2)
    Click 'Reset to default'
    Check 'reset removes the change' ($null -eq (Saved).Looks.aurora)
    Click 'Pink sky'; $l = (Saved).Looks.aurora
    Check 'a preset sets all three colors' ("$($l.Main) $($l.Accent) $($l.Background)" -eq '#FF50AA #7850FF #0A0010')
    Shot 'preset'; Click 'Original'
    Check 'the Original preset restores the defaults' ($null -eq (Saved).Looks.aurora)
    Click 'Main'; Start-Sleep -Milliseconds 400
    $popup = [Windows.Automation.AutomationElement]::RootElement.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition(
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)),
        (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, 'Hex color')))))
    Check 'color picker opens' ($null -ne $popup)
    if ($popup) {
        $popup.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('#FF8800')
        Check 'hex color applies' ((Saved).Looks.aurora.Main -eq '#FF8800')
        $walk = [Windows.Automation.TreeWalker]::RawViewWalker; $top = $popup
        while ($top.Current.NativeWindowHandle -eq 0) { $top = $walk.GetParent($top) }
        $main = $h; $h = [IntPtr]$top.Current.NativeWindowHandle; Shot 'picker'; $h = $main
    }

    Click 'New design'; Click 'WASD'; Click 'Clear keys'
    $combo = Need 'Key behavior' 'ComboBox'
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 300
    $item = $combo.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, 'Pulse')))
    $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 300
    Slide 'Time on' 1200; Slide 'Time off' 400
    $s = Saved; $d = $s.Designs[0]; $k = @($d.Keys.PSObject.Properties)
    Check 'design has 4 pulsing keys' ($k.Count -eq 4 -and $k[0].Value.Fade -and $k[0].Value.OnMs -eq 1200 -and $k[0].Value.OffMs -eq 400)
    Shot 'design'
    Click 'Undo'
    Check 'undo restores the previous timing' ((@((Saved).Designs[0].Keys.PSObject.Properties))[0].Value.OffMs -ne 400)
    Click 'Duplicate'
    $s = Saved
    Check 'duplicate gets its own name' ($s.Designs.Count -eq 2 -and $s.Designs[1].Name -eq 'My design copy' -and $s.Active -eq $s.Designs[1].Id)

    Toggle 'Lights on'; Check 'lights off is saved' (-not (Saved).LightsOn); Toggle 'Lights on'
    Click 'Settings'; Shot 'settings'; Click 'Back to pattern'
    if ($Mouse) { Test-Mouse }
    Pick 'My design'

    Set-Text 'Design name' 'Renamed & <odd> name'; Pick 'Fire'
    Check 'rename is kept when leaving the design' ((Saved).Designs[0].Name -eq 'Renamed & <odd> name' -and (Find 'Renamed & <odd> name' 'ListItem'))
    Pick 'Renamed & <odd> name'; Set-Text 'Design name' '   '; Pick 'Fire'
    Check 'an empty name is ignored' ((Saved).Designs[0].Name -eq 'Renamed & <odd> name')
    Pick 'Renamed & <odd> name'; Click 'WASD'; Click 'Clear keys'
    Check 'clearing keys resets the controls' (-not (Find 'Time on' 'Slider'))
    Shot 'empty'
    foreach ($answer in '2', '1') { # Cancel, then OK
        Click 'Delete'
        $box = $win.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ClassNameProperty, '#32770')))
        $button = $box.FindFirst('Children', (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, $answer)))
        [void][W]::PostMessage([IntPtr]$button.Current.NativeWindowHandle, 0xF5, [IntPtr]::Zero, [IntPtr]::Zero); Start-Sleep -Milliseconds 400
        if ($answer -eq '2') { Check 'cancel keeps the design' ($null -ne (Find 'Renamed & <odd> name' 'ListItem')) }
    }
    $s = Saved
    Check 'delete removes only that design' ($s.Designs.Count -eq 1 -and $s.Active -eq $s.Designs[0].Id -and -not (Find 'Renamed & <odd> name' 'ListItem'))

    $r = New-Object W+R; [void][W]::GetWindowRect($h, [ref]$r)
    [void][W]::MoveWindow($h, $r.L, $r.T, 300, 300, $true); Start-Sleep -Milliseconds 500; Shot 'small'
    [void][W]::MoveWindow($h, $r.L, $r.T, $r.Rt - $r.L, $r.B - $r.T, $true)

    Pick 'Shooting stars'; Start-Sleep 1; $p.Refresh()
    $c = $p.TotalProcessorTime; Start-Sleep 5; $p.Refresh()
    '     CPU with the window open: {0:N1}% of one core, {1:N0} MB' -f (($p.TotalProcessorTime - $c).TotalSeconds / 5 * 100), ($p.PrivateMemorySize64 / 1MB)
    $win.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 1; $p.Refresh(); $c = $p.TotalProcessorTime; Start-Sleep 5; $p.Refresh()
    Check 'closing the window keeps the app running' (-not $p.HasExited)
    '     CPU in the tray: {0:N1}% of one core' -f (($p.TotalProcessorTime - $c).TotalSeconds / 5 * 100)
    $second = Start-Process $exe '--keep-vantage' -PassThru; [void]$second.WaitForExit(5000); Start-Sleep 1; $p.Refresh()
    Check 'opening it twice shows the running copy' ($second.HasExited -and $p.MainWindowHandle -ne 0)
    Start-Process $exe '--quit'; Start-Sleep -Milliseconds 150; Start-Process $exe '--keep-vantage'; [void]$p.WaitForExit(8000); Start-Sleep 4
    $now = @(Get-Process KeyboardLight -ErrorAction SilentlyContinue)
    Check 'reopening right after quitting leaves one copy running' ($p.HasExited -and $now.Count -eq 1)
    if ($now) { $p = $now[0] }
    Check 'quits cleanly' (Quit-App)

    $file = Join-Path $data 'settings.json'
    $names = (Get-Content $file -Raw -Encoding utf8 | ConvertFrom-Json).Designs.Count
    [IO.File]::WriteAllText($file, '{ half a fi'); Open-App; Pick 'Ocean'
    Check 'starts with a damaged file and recovers the designs' ((Find 'New design' 'Button') -and $names -eq 1 -and (Saved).Designs.Count -eq 1)
    Check 'quits cleanly again' (Quit-App)
    Check 'no errors were logged' (-not (Test-Path (Join-Path $data 'log.txt')))
}
finally { if (-not $p.HasExited) { Stop-Process -Id $p.Id } }
if ($script:failed) { "$($script:failed) FAILED"; exit 1 } else { 'all passed' }
