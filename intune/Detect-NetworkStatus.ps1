<#
.SYNOPSIS
    Detection script for Intune Remediations: tells whether the network of the logged-on user is in order.

.DESCRIPTION
    Asks the app for its status (getgovroam.exe /status) and writes one line with the result, which Intune
    shows per device and user in the column "Pre-remediation detection output".

    Exit code 0: in order, or the app is not installed. Exit code 1: something needs attention;
    Intune then runs the remediation script (Repair-NetworkStatus.ps1) when you added it.

    In Intune: Devices > Scripts and remediations > Remediations.
    "Run this script using the logged-on credentials": Yes. The configuration belongs to the user.
    "Run script in 64-bit PowerShell": Yes.

    See doc/Deployment.md, chapter "Monitoring with Intune".

.PARAMETER Exe
    The app to ask. Not used by Intune, which cannot pass parameters; for testing.
#>
param(
    [string]$Exe
)

# The name of the app: getgovroam, or geteduroam when you built that from the same code
$app = 'getgovroam'

# What counts as "in order" next to the status Ok. Add 'NotConfigured' when users
# do not have to use the network, so only users with a problem are reported
$acceptable = @('Ok')

$ErrorActionPreference = 'Stop'

try {
    if (-not $Exe) {
        # Also right in a 32-bit PowerShell, where ProgramFiles is the x86 folder
        $programFiles = if ($env:ProgramW6432) { $env:ProgramW6432 } else { $env:ProgramFiles }
        $Exe = @("$programFiles\$app\$app.exe", "$env:LOCALAPPDATA\$app\$app.exe") |
            Where-Object { Test-Path $_ } | Select-Object -First 1
    }

    if (-not $Exe -or -not (Test-Path $Exe)) {
        Write-Output "$app is not installed"
        exit 0
    }

    $file = Join-Path ([IO.Path]::GetTempPath()) "$app-status-$PID.json"
    $process = Start-Process -FilePath $Exe -ArgumentList '/status', "`"$file`"" -PassThru
    if (-not $process.WaitForExit(120000)) {
        $process.Kill()
        Write-Output "$app /status did not finish"
        exit 1
    }

    if (-not (Test-Path $file)) {
        # A version of the app without /status ends with exit code 1 and writes nothing
        Write-Output "$app did not report a status (exit code $($process.ExitCode)); is it a version with /status?"
        exit 1
    }

    $status = Get-Content $file -Raw -Encoding UTF8 | ConvertFrom-Json
    Remove-Item $file -ErrorAction SilentlyContinue

    $line = "$($status.status) ($($status.exitCode)): $($status.description)"
    if ($status.organisation) { $line += " | $($status.organisation)" }
    if ($status.certificateValidUntil) {
        $line += " | certificate until $(([datetime]$status.certificateValidUntil).ToString('yyyy-MM-dd')) ($($status.daysLeft) days)"
    }
    if ($status.renewal.lastResult) { $line += " | last renewal: $($status.renewal.lastResult)" }
    $line += " | $app $($status.version)"

    Write-Output $line
    if ($acceptable -contains $status.status) { exit 0 } else { exit 1 }
}
catch {
    Write-Output "The status of $app could not be determined: $($_.Exception.Message)"
    exit 1
}
