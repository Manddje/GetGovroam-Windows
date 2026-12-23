<#
.SYNOPSIS
    Detection script for Intune Remediations: tells whether the latest release of the app is installed.

.DESCRIPTION
    Compares the version of the app in Program Files with the latest release on GitHub and writes one line
    with the result, which Intune shows per device in the column "Pre-remediation detection output".

    Exit code 0: the latest release is installed (or the latest release could not be determined).
    Exit code 1: the app is older or not installed; Intune then runs the remediation script
    (Install-LatestVersion.ps1), which installs the latest release.

    In Intune: Devices > Scripts and remediations > Remediations.
    "Run this script using the logged-on credentials": No. The app is installed for the computer.
    "Run script in 64-bit PowerShell": Yes.

    See doc/Deployment.md, chapter "Installing the latest release with Intune".
#>

# The name of the app: getgovroam, or geteduroam when you built that from the same code
$app = 'getgovroam'

# The repository on GitHub that has the releases
$repository = 'Manddje/getgovroam-windows'

# Install the app on computers that do not have it. $false: only update computers that have it
$installWhenMissing = $true

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

# The address of the latest release forwards to the address of its tag (.../releases/tag/v4.3.0).
# Reading that needs no API of GitHub, which only answers a limited number of times per hour per network
function Get-LatestVersion {
    $request = [Net.HttpWebRequest]::Create("https://github.com/$repository/releases/latest")
    $request.Method = 'HEAD'
    $request.AllowAutoRedirect = $false
    $request.Timeout = 30000
    $request.UserAgent = "$app-intune"
    $response = $request.GetResponse()
    try { $location = $response.Headers['Location'] } finally { $response.Close() }

    if ("$location" -notmatch '/releases/tag/v?(\d+(\.\d+){1,3})$') {
        throw "GitHub did not tell the latest release of $repository"
    }
    return [version]$Matches[1]
}

function Get-InstalledVersion {
    # Also right in a 32-bit PowerShell, where ProgramFiles is the x86 folder
    $programFiles = if ($env:ProgramW6432) { $env:ProgramW6432 } else { $env:ProgramFiles }
    $exe = "$programFiles\$app\$app.exe"
    if (-not (Test-Path $exe)) { return $null }

    $info = (Get-Item $exe).VersionInfo
    return [version]"$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)"
}

try {
    $installed = Get-InstalledVersion
    if (-not $installed -and -not $installWhenMissing) {
        Write-Output "$app is not installed"
        exit 0
    }

    try {
        $latest = Get-LatestVersion
    }
    catch {
        # Without internet there is nothing the remediation script could do either
        Write-Output "The latest release could not be determined: $($_.Exception.Message) | installed: $(if ($installed) { $installed } else { 'no' })"
        exit 0
    }

    # The release 4.3 and the installed 4.3.0 are the same
    $latest = [version]"$($latest.Major).$($latest.Minor).$([Math]::Max($latest.Build, 0))"

    if (-not $installed) {
        Write-Output "$app is not installed, the latest release is $latest"
        exit 1
    }

    if ($installed -lt $latest) {
        Write-Output "$app $installed is installed, the latest release is $latest"
        exit 1
    }

    Write-Output "$app $installed is installed, the latest release is $latest"
    exit 0
}
catch {
    Write-Output "The version of $app could not be determined: $($_.Exception.Message)"
    exit 1
}
