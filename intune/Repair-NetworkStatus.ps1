<#
.SYNOPSIS
    Remediation script for Intune Remediations: repairs the network of the logged-on user where that is
    possible without the user, and otherwise shows the app so the user can log in.

.DESCRIPTION
    Runs when the detection script (Detect-NetworkStatus.ps1) ends with exit code 1.

    1. Renews the certificate (getgovroam.exe /refresh). With an expired certificate or a missing
       Wi-Fi profile it is renewed and installed anyway (/refresh /force).
    2. When the user has to log in (again), or has not configured the network yet, the app is started
       for the user. With the setting InstitutionId the app goes to the login by itself.
       Set $showApp to $false below to never show anything to the user.

    The line this script writes is shown by Intune in the column "Post-remediation detection output"
    only when you add that column; Intune runs the detection script again afterwards.

    "Run this script using the logged-on credentials": Yes. "Run script in 64-bit PowerShell": Yes.

.PARAMETER Exe
    The app to use. Not used by Intune, which cannot pass parameters; for testing.
#>
param(
    [string]$Exe
)

# The name of the app: getgovroam, or geteduroam when you built that from the same code
$app = 'getgovroam'

# Show the app to the user when only the user can solve it (log in). $false: only repair silently
$showApp = $true

$ErrorActionPreference = 'Stop'

function Invoke-App([string[]]$Arguments, [int]$TimeoutSeconds) {
    $process = Start-Process -FilePath $Exe -ArgumentList $Arguments -PassThru
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill()
        throw "$app $($Arguments -join ' ') did not finish"
    }
    return $process.ExitCode
}

try {
    if (-not $Exe) {
        $programFiles = if ($env:ProgramW6432) { $env:ProgramW6432 } else { $env:ProgramFiles }
        $Exe = @("$programFiles\$app\$app.exe", "$env:LOCALAPPDATA\$app\$app.exe") |
            Where-Object { Test-Path $_ } | Select-Object -First 1
    }

    if (-not $Exe -or -not (Test-Path $Exe)) {
        Write-Output "$app is not installed"
        exit 1
    }

    # The exit codes of /status: 0 in order, 10 not configured, 11 expires soon, 12 expired,
    # 13 the user has to log in again, 14 the Wi-Fi profile is missing
    $before = Invoke-App @('/status') 120
    $done = @()

    if ($before -in 11, 12, 14) {
        # The app tries again for some minutes when the server cannot be reached
        $arguments = if ($before -eq 11) { @('/refresh') } else { @('/refresh', '/force') }
        $refresh = Invoke-App $arguments 900
        $done += "renewal ended with exit code $refresh"
    }

    $after = Invoke-App @('/status') 120

    if ($after -in 10, 12, 13 -and $showApp) {
        if ($after -eq 10) {
            # Only shows itself when the administrator has set the organisation
            Start-Process -FilePath $Exe -ArgumentList '/autoconfigure'
        }
        else {
            Start-Process -FilePath $Exe
        }
        $done += 'the app is shown to the user'
    }

    Write-Output "Status $before, now $after; $(if ($done) { $done -join ', ' } else { 'nothing to do' })"
    if ($after -eq 0) { exit 0 } else { exit 1 }
}
catch {
    Write-Output "The network of $app could not be repaired: $($_.Exception.Message)"
    exit 1
}
