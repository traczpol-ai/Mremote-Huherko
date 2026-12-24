<#
.SYNOPSIS
Installs Huherko Remote with its installer, starts it with sample data and photographs the real windows.

.DESCRIPTION
For a disposable CI runner only: it installs the program and writes to the data folder of the application.
Every picture is a copy of the screen. The sample hosts use example.com and 192.0.2.0/24, without passwords.
#>
param([Parameter(Mandatory)] [string] $OutDir, [Parameter(Mandatory)] [string] $Repo)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path $Repo).Path
New-Item $OutDir -ItemType Directory -Force | Out-Null

Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public class Win {
    public IntPtr Handle; public uint Pid; public string Title; public string Class;
    public int X, Y, W, H;
    public override string ToString() => $"[{Pid}] {Class} '{Title}' {X},{Y} {W}x{H}";
}

public static class Native {
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetInt(IntPtr h, int a, out int v, int size);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint x, uint y, uint d, IntPtr e);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

    public static void Click(int x, int y) {
        SetCursorPos(x, y); System.Threading.Thread.Sleep(120);
        mouse_event(2, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(60); mouse_event(4, 0, 0, 0, IntPtr.Zero);
    }

    // The visible controls of a classic dialog, such as the pages of Windows Installer.
    public static List<Win> Children(IntPtr parent) {
        var list = new List<Win>();
        EnumChildWindows(parent, (h, l) => {
            if (!IsWindowVisible(h)) return true;
            var t = new StringBuilder(2000); GetWindowText(h, t, 2000);
            GetWindowRect(h, out RECT r);
            list.Add(new Win { Handle = h, Title = t.ToString().Replace("&", ""), Class = "", X = r.L, Y = r.T, W = r.R - r.L, H = r.B - r.T });
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static List<Win> Windows() {
        var list = new List<Win>();
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            if (DwmGetInt(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (DwmGetWindowAttribute(h, 9, out RECT r, 16) != 0) GetWindowRect(h, out r);
            if (r.R - r.L < 2 || r.B - r.T < 2) return true;
            var t = new StringBuilder(300); GetWindowText(h, t, 300);
            var c = new StringBuilder(300); GetClassName(h, c, 300);
            GetWindowThreadProcessId(h, out uint pid);
            list.Add(new Win { Handle = h, Pid = pid, Title = t.ToString(), Class = c.ToString(), X = r.L, Y = r.T, W = r.R - r.L, H = r.B - r.T });
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
'@

[Native]::SetProcessDPIAware() | Out-Null
$problems = [System.Collections.Generic.List[string]]::new()

function Save-Area([string] $Name, [int] $X, [int] $Y, [int] $W, [int] $H) {
    $bitmap = [System.Drawing.Bitmap]::new($W, $H)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($X, $Y, 0, 0, $bitmap.Size)
    $bitmap.Save((Join-Path $OutDir "$Name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose()
    Write-Host "Saved $Name ${W}x$H"
}
function Save-Window([string] $Name, $Window) {
    $now = [Native]::Windows() | Where-Object Handle -eq $Window.Handle
    if (!$now) { throw "The window for $Name is gone" }
    Save-Area $Name $now.X $now.Y $now.W $now.H
}
function Save-Screen([string] $Name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    Save-Area $Name $b.X $b.Y $b.Width $b.Height
}
function Wait-Window([scriptblock] $Filter, [int] $Seconds = 60) {
    $end = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $end) {
        $w = [Native]::Windows() | Where-Object $Filter | Select-Object -First 1
        if ($w) { return $w }
        Start-Sleep -Milliseconds 200
    }
    [Native]::Windows() | ForEach-Object { Write-Host "  $_" }
    throw "No window for: $Filter"
}
function Show-Windows([uint32] $ProcessId) {
    [Native]::Windows() | Where-Object Pid -eq $ProcessId | ForEach-Object { Write-Host "  $_" }
}
# A step that fails leaves a picture of the screen and lets the others run.
function Step([string] $Name, [scriptblock] $Action) {
    Write-Host "== $Name"
    try { & $Action }
    catch {
        Write-Host "::warning title=$Name::$($_.Exception.Message)"
        Write-Host $_.ScriptStackTrace
        $problems.Add($Name)
        Save-Screen "zz-failed-$($Name -replace '[^\w-]', '_')"
    }
}

$auto = [System.Windows.Automation.AutomationElement]
function Find-Element([uint32] $ProcessId, [string] $Name, [string[]] $Types, [int] $Seconds = 15) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new($auto::ProcessIdProperty, [int] $ProcessId),
        [System.Windows.Automation.PropertyCondition]::new($auto::NameProperty, $Name))
    $end = (Get-Date).AddSeconds($Seconds)
    do {
        foreach ($w in [Native]::Windows() | Where-Object Pid -eq $ProcessId) {
            try { $found = $auto::FromHandle($w.Handle).FindAll('Subtree', $condition) } catch { continue }
            foreach ($e in $found) {
                $type = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.'
                if ($Types -and $type -notin $Types) { continue }
                if ($e.Current.IsOffscreen -or $e.Current.BoundingRectangle.IsEmpty) { continue }
                return $e
            }
        }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $end)
    throw "No element '$Name' ($($Types -join ', '))"
}
function Click-Element([uint32] $ProcessId, [string] $Name, [string[]] $Types, [int] $OffsetX = -1) {
    $r = (Find-Element $ProcessId $Name $Types).Current.BoundingRectangle
    $x = if ($OffsetX -ge 0) { $r.X + $OffsetX } else { $r.X + $r.Width / 2 }
    [Native]::Click([int] $x, [int] ($r.Y + $r.Height / 2))
    Start-Sleep -Milliseconds 700
}
function Move-MouseAway { [Native]::SetCursorPos([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width - 2, 2) | Out-Null; Start-Sleep -Milliseconds 900 }

function Start-App([string] $SplashName) {
    $script:app = Start-Process $exe -PassThru
    $end = (Get-Date).AddSeconds(90); $frame = 0; $main = $null
    while ((Get-Date) -lt $end -and !$main) {
        $windows = @([Native]::Windows() | Where-Object Pid -eq $app.Id)
        $splash = $windows | Where-Object { $_.Class -like 'HwndWrapper*' -and $_.W -gt 400 -and $_.H -lt 200 } | Select-Object -First 1
        if ($splash -and $SplashName -and $frame -lt 80) { Save-Window "$SplashName-frame$('{0:d2}' -f $frame)" $splash; $frame++ }
        if (!$splash) { $main = $windows | Where-Object { $_.Title -like '*Huherko Remote*' -and $_.Class -like 'WindowsForms*' -and $_.W -gt 300 } | Select-Object -First 1 }
        Start-Sleep -Milliseconds 60
        if ($app.HasExited) { throw "The application ended with code $($app.ExitCode)" }
    }
    if (!$main) { Show-Windows $app.Id; throw 'The main window did not appear' }
    Start-Sleep -Seconds 5
    Show-Windows $app.Id
    $script:main = $main
}
function Set-MainWindow {
    [Native]::ShowWindow($main.Handle, 9) | Out-Null
    [Native]::SetWindowPos($main.Handle, [IntPtr]::Zero, 100, 60, 1440, 880, 0x40) | Out-Null
    [Native]::SetForegroundWindow($main.Handle) | Out-Null
    Start-Sleep -Seconds 2
}
function Stop-App([string] $QuestionName = 'at-end') {
    if (!$app -or $app.HasExited) { return }
    [Native]::PostMessage($main.Handle, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    if (!$app.WaitForExit(5000)) {
        $question = [Native]::Windows() | Where-Object { $_.Pid -eq $app.Id -and $_.Class -eq '#32770' } | Select-Object -First 1
        if ($question) {
            Write-Host "Question at the end: $question"
            Save-Window "question-$(Get-Date -Format HHmmss)" $question
            $no = [Native]::Children($question.Handle) | Where-Object Title -eq 'No' | Select-Object -First 1
            if ($no) { [Native]::Click($no.X + $no.W / 2, $no.Y + $no.H / 2) }
        }
    }
    if (!$app.WaitForExit(20000)) { Show-Windows $app.Id; Save-Screen 'zz-not-closed'; $problems.Add('The application did not close'); $app.Kill() }
    Start-Sleep -Seconds 1
}
# Changes one saved option while the application is closed.
function Set-Option([string] $Page, [string] $Name, [string] $Value) {
    $file = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Huherko\HuherkoRemote_*\*\user.config') | Select-Object -First 1
    $xml = [xml](Get-Content $file.FullName -Raw)
    $section = "HuherkoRemote.Properties.$Page"
    $group = $xml.SelectSingleNode("//configSections/sectionGroup[@name='userSettings']")
    if (!$group.SelectSingleNode("section[@name='$section']")) {
        $new = $group.SelectSingleNode('section').Clone(); $new.SetAttribute('name', $section); $group.AppendChild($new) | Out-Null
    }
    $node = $xml.SelectSingleNode("//userSettings/*[local-name()='$section']")
    if (!$node) { $node = $xml.SelectSingleNode('//userSettings').AppendChild($xml.CreateElement($section)) }
    $setting = $node.SelectSingleNode("setting[@name='$Name']")
    if (!$setting) {
        $setting = $node.AppendChild($xml.CreateElement('setting'))
        $setting.SetAttribute('name', $Name); $setting.SetAttribute('serializeAs', 'String')
        $setting.AppendChild($xml.CreateElement('value')) | Out-Null
    }
    $setting.SelectSingleNode('value').InnerText = $Value
    $xml.Save($file.FullName)
}

# ---- Screen
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force } catch { Write-Host "Resolution not changed: $_" }
Start-Sleep -Seconds 3
Write-Host "Screen: $([System.Windows.Forms.Screen]::PrimaryScreen.Bounds)"
(New-Object -ComObject Shell.Application).MinimizeAll()
# A message of the runner itself stands in the middle of the screen. It is moved to the corner.
[Native]::Windows() | Where-Object Title -eq 'System Properties' | ForEach-Object { [Native]::SetWindowPos($_.Handle, [IntPtr]::Zero, 1500, 1000, 0, 0, 0x15) | Out-Null }
Start-Sleep -Seconds 2
[Native]::Windows() | ForEach-Object { Write-Host "  $_" }

$exe = Join-Path $root 'HuherkoRemote\bin\x64\Release\HuherkoRemote.exe'
Write-Host "Application: $exe"

# ---- First start, without data
Step 'first start' {
    Start-App ''
    Set-MainWindow; Move-MouseAway
    Save-Window 'main-first-start' $main
}
Stop-App

# ---- Sample data
$dataDir = Join-Path $env:APPDATA 'Huherko Remote'
New-Item $dataDir -ItemType Directory -Force | Out-Null
$source = [xml](Get-Content (Join-Path $root 'HuherkoRemote.Tests\Resources\ConnectionsFile29\confCons_v2_9.xml') -Raw)
$rootNode = $source.DocumentElement
$template = $rootNode.SelectSingleNode("Node[@Type='Connection']").Clone()
$folderTemplate = $rootNode.SelectSingleNode("Node[@Type='Container']").Clone()
foreach ($child in @($folderTemplate.ChildNodes)) { $folderTemplate.RemoveChild($child) | Out-Null }
foreach ($child in @($rootNode.ChildNodes)) { $rootNode.RemoveChild($child) | Out-Null }
function Add-Node($Parent, $From, [hashtable] $Values) {
    $node = $From.Clone()
    foreach ($a in @($node.Attributes | Where-Object { $_.Name -match 'Password$|AccessToken$|Username$|Domain$' -and $_.Name -notlike 'Inherit*' })) { $a.Value = '' }
    $node.SetAttribute('Id', [guid]::NewGuid().ToString())
    foreach ($k in $Values.Keys) { $node.SetAttribute($k, $Values[$k]) }
    $Parent.AppendChild($node)
}
$prod = Add-Node $rootNode $folderTemplate @{ Name = 'Production'; Descr = 'Sample production servers'; Icon = 'Production'; Expanded = 'true' }
$lab = Add-Node $rootNode $folderTemplate @{ Name = 'Lab'; Descr = 'Sample lab'; Icon = 'Test Server'; Expanded = 'true' }
$net = Add-Node $rootNode $folderTemplate @{ Name = 'Network'; Descr = 'Sample network devices'; Icon = 'Infrastructure'; Expanded = 'true' }
$items = @(
    @($prod, 'Domain controller', 'dc01.example.com', 'RDP', '3389', 'Domain Controller', 'Sample domain controller'),
    @($prod, 'File server', 'files.example.com', 'RDP', '3389', 'File Server', 'Sample file server'),
    @($prod, 'Database', 'db01.example.com', 'SSH2', '22', 'Database', 'Sample database server'),
    @($prod, 'Web portal', 'www.example.com', 'HTTPS', '443', 'Web Server', 'Sample web site'),
    @($lab, 'Linux test host', '192.0.2.10', 'SSH2', '22', 'Linux', 'Sample Linux host'),
    @($lab, 'Windows test host', '192.0.2.20', 'RDP', '3389', 'Windows', 'Sample Windows host'),
    @($lab, 'VNC workstation', '192.0.2.30', 'VNC', '5900', 'Workstation', 'Sample workstation'),
    @($net, 'Router', '192.0.2.1', 'SSH2', '22', 'Router', 'Sample router'),
    @($net, 'Switch', '192.0.2.2', 'Telnet', '23', 'Switch', 'Sample switch'))
foreach ($i in $items) {
    Add-Node $i[0] $template @{ Name = $i[1]; Hostname = $i[2]; Protocol = $i[3]; Port = $i[4]; Icon = $i[5]; Descr = $i[6]; Username = 'demo' } | Out-Null
}
$source.Save((Join-Path $dataDir 'confCons.xml'))

function Save-About([string] $Name, [string] $Help, [string] $About) {
    Click-Element $app.Id $Help 'MenuItem'
    Move-MouseAway; Save-Window "$Name-help-menu" $main
    Click-Element $app.Id $About 'MenuItem'
    Start-Sleep -Seconds 1; Move-MouseAway; Save-Window "$Name-about" $main
}
function Open-Options([string] $Tools, [string] $Options) {
    Click-Element $app.Id $Tools 'MenuItem'
    Click-Element $app.Id $Options 'MenuItem'
    Start-Sleep -Seconds 3; Show-Windows $app.Id
}
function Save-OptionPage([string] $Name, [string] $Page) {
    $isList = [System.Windows.Automation.PropertyCondition]::new($auto::AutomationIdProperty, 'lstOptionPages')
    $hasName = [System.Windows.Automation.PropertyCondition]::new($auto::NameProperty, $Page)
    $list = $auto::FromHandle($main.Handle).FindFirst('Descendants', $isList)
    if (!$list) { throw 'No list of option pages' }
    $item = $list.FindFirst('Descendants', $hasName)
    if (!$item) {
        $list.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { Write-Host "  $($_.Current.ControlType.ProgrammaticName) '$($_.Current.Name)'" }
        throw "No option page '$Page'"
    }
    $r = $item.Current.BoundingRectangle
    [Native]::Click([int] ($r.X + [Math]::Min(40, $r.Width / 2)), [int] ($r.Y + $r.Height / 2))
    Start-Sleep -Milliseconds 1200; Move-MouseAway; Save-Window $Name $main
}


@'
<?xml version="1.0" encoding="utf-8"?>
<Apps>
  <App DisplayName="Ping" Category="Network" FileName="ping.exe" Arguments="%HOSTNAME%" WorkingDir="" RunElevated="False" WaitForExit="True" TryToIntegrate="False" ShowOnToolbar="True" />
  <App DisplayName="Traceroute" Category="Network" FileName="tracert.exe" Arguments="%HOSTNAME%" WorkingDir="" RunElevated="False" WaitForExit="False" TryToIntegrate="True" ShowOnToolbar="False" />
  <App DisplayName="Notepad" Category="Editors" FileName="notepad.exe" Arguments="" WorkingDir="C:\Temp" RunElevated="True" WaitForExit="False" TryToIntegrate="False" ShowOnToolbar="True" />
  <App DisplayName="Calculator" Category="" FileName="calc.exe" Arguments="" WorkingDir="" RunElevated="False" WaitForExit="False" TryToIntegrate="False" ShowOnToolbar="True" />
</Apps>
'@ | Set-Content (Join-Path $dataDir 'extApps.xml') -Encoding utf8

# Shows the connections above the properties, as a user can arrange them. By default they are two tabs.
$layoutFile = Join-Path $dataDir 'pnlLayout.xml'
if (Test-Path $layoutFile) {
    $layout = [xml](Get-Content $layoutFile -Raw)
    $dock = $layout.DocumentElement
    $tree = $dock.SelectSingleNode("Contents/Content[@PersistString='HuherkoRemote.UI.Window.ConnectionTreeWindow']").GetAttribute('ID')
    $config = $dock.SelectSingleNode("Contents/Content[@PersistString='HuherkoRemote.UI.Window.ConfigWindow']").GetAttribute('ID')
    $pane = $dock.SelectSingleNode("Panes/Pane[@DockState='DockLeft'][Contents/Content[@RefID='$tree']][Contents/Content[@RefID='$config']]")
    if ($pane) {
        $panes = $dock.SelectSingleNode('Panes')
        $newPane = $pane.Clone()
        $newId = $panes.GetAttribute('Count')
        $newPane.SetAttribute('ID', $newId)
        foreach ($part in @(@($pane, $tree), @($newPane, $config))) {
            $contents = $part[0].SelectSingleNode('Contents')
            foreach ($c in @($contents.SelectNodes('Content'))) { if ($c.GetAttribute('RefID') -ne $part[1]) { $contents.RemoveChild($c) | Out-Null } else { $c.SetAttribute('ID', '0') } }
            $contents.SetAttribute('Count', '1'); $part[0].SetAttribute('ActiveContent', $part[1])
        }
        $panes.AppendChild($newPane) | Out-Null
        $panes.SetAttribute('Count', [string] ([int] $newId + 1))
        $nested = $dock.SelectSingleNode("DockWindows/DockWindow[@DockState='DockLeft']/NestedPanes")
        $place = $nested.SelectSingleNode("Pane[@RefID='$($pane.GetAttribute('ID'))']")
        $newPlace = $place.Clone()
        $newPlace.SetAttribute('ID', $nested.GetAttribute('Count')); $newPlace.SetAttribute('RefID', $newId)
        $newPlace.SetAttribute('PrevPane', $pane.GetAttribute('ID')); $newPlace.SetAttribute('Alignment', 'Bottom'); $newPlace.SetAttribute('Proportion', '0.6')
        $nested.AppendChild($newPlace) | Out-Null
        $nested.SetAttribute('Count', [string] ([int] $nested.GetAttribute('Count') + 1))
        $dock.SetAttribute('DockLeftPortion', '0.3')
        $layout.Save($layoutFile)
    }
    else { Get-Content $layoutFile | Write-Host }
}
else { Write-Host 'No saved layout' }


Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Threading;
public static class Mouse {
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint x, uint y, uint d, IntPtr e);
    public static void Down(int x, int y) { SetCursorPos(x, y); Thread.Sleep(200); mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(200); }
    // Real movements, because Windows starts dragging only after them.
    public static void Move(int dx, int dy) { mouse_event(1, (uint)dx, (uint)dy, 0, IntPtr.Zero); Thread.Sleep(60); }
    public static void To(int x, int y) { SetCursorPos(x, y); Thread.Sleep(150); mouse_event(1, 1, 0, 0, IntPtr.Zero); Thread.Sleep(150); }
    public static void Up() { mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(500); }
    public static void Right(int x, int y) { SetCursorPos(x, y); Thread.Sleep(200); mouse_event(8, 0, 0, 0, IntPtr.Zero); Thread.Sleep(60); mouse_event(16, 0, 0, 0, IntPtr.Zero); Thread.Sleep(700); }
}
'@
$rowTypes = 'ListItem', 'DataItem', 'TreeItem', 'Text', 'Edit'
function Get-Row([string] $Name) { (Find-Element $app.Id $Name $rowTypes 20).Current.BoundingRectangle }
function Send-Keys([string] $Keys) { [System.Windows.Forms.SendKeys]::SendWait($Keys); Start-Sleep -Milliseconds 700 }
# The first save tells about the new file format.
function Close-Message {
    $message = [Native]::Windows() | Where-Object { $_.Pid -eq $app.Id -and $_.Handle -ne $main.Handle -and $_.W -lt 700 } | Select-Object -First 1
    if ($message) { Write-Host "Message: $message"; [Native]::SetForegroundWindow($message.Handle) | Out-Null; Send-Keys '{ENTER}'; Start-Sleep 1 }
}
function Shoot([string] $Name) { Save-Window $Name $main }

foreach ($theme in 'light', 'dark') {
    Step "$theme start" {
        if ($theme -eq 'dark') {
            Set-Option 'OptionsThemePage' 'ThemeName' 'vs2015darkNG'
            Set-Option 'OptionsThemePage' 'IsActiveThemeDark' 'True'
            Set-Option 'OptionsThemePage' 'ThemingActive' 'True'
        }
        else {
            Set-Option 'OptionsAppearancePage' 'ShowDescriptionTooltipsInTree' 'True'
        }
        Start-App ''
        Set-MainWindow
        Click-Element $app.Id 'Domain controller' $rowTypes 60
        Move-MouseAway
        Shoot "$theme-tree"
    }
    if ($theme -eq 'light') {
        Step 'keys' {
            Send-Keys '{LEFT}'; Shoot 'tree-key-left'
            Send-Keys '{LEFT}'; Start-Sleep 2; Close-Message; Shoot 'tree-key-left-left'
            Send-Keys '{RIGHT}'; Start-Sleep 1; Send-Keys '{RIGHT}'; Shoot 'tree-key-right-right'
            Send-Keys '+{DOWN}'; Send-Keys '+{DOWN}'; Shoot 'tree-multiselect'
        }
        Step 'rename' {
            Click-Element $app.Id 'File server' $rowTypes 40
            Send-Keys '{F2}'; Shoot 'tree-rename'
            Send-Keys 'Renamed server{ENTER}'; Shoot 'tree-renamed'
        }
        Step 'tooltip' {
            $r = Get-Row 'Database'; [Native]::SetCursorPos($r.X + 60, $r.Y + 8) | Out-Null; [Mouse]::Move(2, 0); Start-Sleep 2; Shoot 'tree-tooltip'; Move-MouseAway
        }
        Step 'drag onto' {
            $from = Get-Row 'Router'; $to = Get-Row 'Lab'
            [Mouse]::Down($from.X + 65, $from.Y + 8); 1..8 | ForEach-Object { [Mouse]::Move(0, -2) }
            [Mouse]::To($to.X + 45, $to.Y + 8); Start-Sleep 1; Shoot 'drag-item'
            [Mouse]::To($to.X + 45, $to.Y + 1); Start-Sleep 1; Shoot 'drag-above'
            $own = Get-Row 'Network'; [Mouse]::To($own.X + 45, $own.Y + 8); Start-Sleep 1; Shoot 'drag-refused'
            [Mouse]::To($to.X + 45, $to.Y + 8); Start-Sleep 1; [Mouse]::Up(); Move-MouseAway; Shoot 'drag-dropped'
        }
        Step 'expander' {
            $r = Get-Row 'Lab'; [Native]::Click($r.X + 25, $r.Y + 8); Start-Sleep 1; Move-MouseAway; Shoot 'tree-collapsed-by-mouse'
        }
        Step 'context menu' { $r = Get-Row 'Domain controller'; [Mouse]::Right($r.X + 60, $r.Y + 8); Save-Screen 'tree-menu'; Shoot 'tree-menu-window'; Send-Keys '{ESC}' }
        Step 'typing' {
            Click-Element $app.Id 'Production' $rowTypes 40
            Send-Keys 'win'; Move-MouseAway; Shoot 'tree-typing'
        }
    }
    Step "$theme tools" {
        Click-Element $app.Id 'Tools' 'MenuItem'
        Click-Element $app.Id 'External Tool' 'MenuItem'
        Start-Sleep 2; Move-MouseAway; Shoot "$theme-external-tools"
        Click-Element $app.Id 'Ping' $rowTypes 20
        Move-MouseAway; Shoot "$theme-external-tools-selected"
    }
    if ($theme -eq 'light') {
        Step 'tools header' {
            $w = [Native]::Windows() | Where-Object Handle -eq $main.Handle; $h = @{ X = $w.X + 582; Y = $w.Y + 110 }
            [Native]::Click($h.X + 10, $h.Y + 8); Start-Sleep 1; Move-MouseAway; Shoot 'external-tools-sorted'
            [Mouse]::Right($h.X + 10, $h.Y + 8); Save-Screen 'external-tools-header-menu'; Send-Keys '{ESC}'; [Native]::Click($h.X + 10, $h.Y + 8); Start-Sleep 1; Move-MouseAway; Shoot 'external-tools-sorted-down'; [Mouse]::Right($h.X + 10, $h.Y + 8); Send-Keys '{DOWN}{DOWN}{DOWN}{DOWN}{DOWN}{ENTER}'; Shoot 'external-tools-header-command'
        }
        Step 'tools edit' { Click-Element $app.Id 'Ping' $rowTypes 20; Send-Keys '{F2}'; Move-MouseAway; Shoot 'external-tools-edit'; Send-Keys '{TAB}'; Shoot 'external-tools-edit-tab'; Send-Keys '{ESC}' }
    }
    Step "$theme options" {
        Open-Options 'File' 'Options'; Move-MouseAway; Shoot "$theme-options"
        Save-OptionPage "$theme-options-theme" 'Theme'
    }
    Stop-App
}

Get-ChildItem $dataDir, (Join-Path $env:LOCALAPPDATA 'Huherko Remote') -Filter *.log -File -ErrorAction Ignore | ForEach-Object {
    Write-Host "Log $($_.FullName)"
    Get-Content $_.FullName | Where-Object { $_ -match ' (ERROR|WARN|FATAL) ' } | Select-Object -First 60 | Write-Host
}
Write-Host "Steps with problems: $($problems.Count) $($problems -join ', ')"
