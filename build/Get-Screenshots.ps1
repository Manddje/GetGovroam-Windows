<#
.SYNOPSIS
    Starts the application and saves screenshots of its window, to review a change of the interface.

.DESCRIPTION
    Used by the build, where nobody can look at the window. The screenshots are taken of the screens
    that can be reached without an account: the start screen, the search for an organisation and the menu.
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

function Save-Screenshot([string] $Title, [switch] $Screen) {
    if ($Screen) {
        $area = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    } else {
        $rect = New-Object Native.Window+Rect
        [Native.Window]::GetWindowRect($script:process.MainWindowHandle, [ref] $rect) | Out-Null
        $area = New-Object System.Drawing.Rectangle $rect.Left, $rect.Top, ($rect.Right - $rect.Left), ($rect.Bottom - $rect.Top)
    }

    $bitmap = New-Object System.Drawing.Bitmap $area.Width, $area.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($area.Left, $area.Top, 0, 0, $bitmap.Size)
    $file = Join-Path $Output "$name-$Title.png"
    $bitmap.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
    "Saved $file ($($area.Width) x $($area.Height))"
}

function Find-Button {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    $script:window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Invoke-Button($Button, [int] $WaitSeconds = 3) {
    $Button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds $WaitSeconds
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
    $script:window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)

    # The button on the start screen that opens the search for an organisation
    $start = Find-Button | Where-Object { $_.Current.Name -match 'roam' } | Select-Object -First 1
    if ($start) {
        Invoke-Button $start
        Save-Screenshot '2-search'

        Send-Keys $Search -WaitSeconds 6
        Save-Screenshot '3-results'

        # The first organisation in the list, and the page that follows it
        $condition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
        $item = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($item) {
            $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            Start-Sleep -Seconds 1
            Save-Screenshot '4-selected'

            $next = Find-Button | Where-Object { $_.Current.AutomationId -eq 'Next' } | Select-Object -First 1
            if ($next -and $next.Current.IsEnabled) {
                Invoke-Button $next -WaitSeconds 8
                Save-Screenshot '5-next'
            }
        } else {
            "No organisation was found for '$Search', no screenshots of a selected organisation"
        }
    } else {
        'The button to connect was not found, no screenshots of the search'
    }

    # The menu opens at the mouse and is a window of its own, so the whole screen is saved
    $menu = Find-Button | Where-Object { $_.Current.AutomationId -eq 'AppMenu' } | Select-Object -First 1
    if ($menu) {
        $bounds = $menu.Current.BoundingRectangle
        [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point(
            [int]($bounds.Left + $bounds.Width / 2), [int]($bounds.Top + $bounds.Height))
        Invoke-Button $menu
        Save-Screenshot '6-menu' -Screen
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
