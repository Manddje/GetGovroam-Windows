<#
.SYNOPSIS
    Starts the application and saves screenshots of its window, to review a change of the interface.

.DESCRIPTION
    Used by the build, where nobody can look at the window. The screenshots are taken of the screens
    that can be reached without an account: the start screen, the search results and the menu.
    Runs in Windows PowerShell on a desktop session.

.EXAMPLE
    build\Get-Screenshots.ps1 -Exe artifacts\getgovroam.exe -Output artifacts\screenshots
#>
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [string] $Output,
    # Typed in the search box to show the list of organisations
    [string] $Search = 'gemeente'
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type -Namespace Native -Name Window -MemberDefinition @'
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
'@
[Native.Window]::SetProcessDPIAware() | Out-Null

New-Item -ItemType Directory -Force $Output | Out-Null
$Output = (Resolve-Path $Output).Path
$name = [IO.Path]::GetFileNameWithoutExtension($Exe)

function Save-Screenshot([string] $Title, [int] $Margin = 0) {
    $rect = New-Object Native.Window+Rect
    [Native.Window]::GetWindowRect($script:process.MainWindowHandle, [ref] $rect) | Out-Null
    $left = [Math]::Max(0, $rect.Left - $Margin)
    $top = [Math]::Max(0, $rect.Top - $Margin)
    $width = $rect.Right + $Margin - $left
    $height = $rect.Bottom + $Margin - $top

    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($left, $top, 0, 0, $bitmap.Size)
    $file = Join-Path $Output "$name-$Title.png"
    $bitmap.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
    "Saved $file ($width x $height)"
}

function Send-Keys([string] $Keys, [int] $WaitSeconds = 2) {
    [Native.Window]::SetForegroundWindow($script:process.MainWindowHandle) | Out-Null
    [System.Windows.Forms.SendKeys]::SendWait($Keys)
    Start-Sleep -Seconds $WaitSeconds
}

$script:process = Start-Process $Exe -PassThru
try {
    # The window appears after the application has checked the Wi-Fi of the computer
    for ($i = 0; $i -lt 60 -and $process.MainWindowHandle -eq [IntPtr]::Zero; $i++) {
        Start-Sleep -Seconds 1
        $process.Refresh()
        if ($process.HasExited) { throw "$name stopped with exit code $($process.ExitCode) before it showed a window" }
    }
    if ($process.MainWindowHandle -eq [IntPtr]::Zero) { throw "$name did not show a window" }
    [Native.Window]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
    Start-Sleep -Seconds 5
    Save-Screenshot '1-start'

    Send-Keys $Search -WaitSeconds 6
    Save-Screenshot '2-search'

    Send-Keys '{DOWN}' -WaitSeconds 1
    Save-Screenshot '3-selected'

    Send-Keys '{ENTER}' -WaitSeconds 6
    Save-Screenshot '4-next'

    # The menu is a window of its own that can fall outside the main window
    $window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'AppMenu')
    $menu = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if ($menu) {
        $menu.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Seconds 2
        Save-Screenshot '5-menu' -Margin 220
        Send-Keys '{ESC}' -WaitSeconds 1
    } else {
        'The menu button was not found, no screenshot of the menu'
    }
}
finally {
    if (-not $process.HasExited) {
        $process.Kill()
        $process.WaitForExit()
    }
}
