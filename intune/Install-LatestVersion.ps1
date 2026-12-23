<#
.SYNOPSIS
    Remediation script for Intune Remediations: installs the latest release of the app from GitHub.

.DESCRIPTION
    Runs when the detection script (Detect-AppVersion.ps1) ends with exit code 1, on the schedule of the
    remediation or for one device with "Run remediation" in the menu of the device in Intune.

    1. Asks GitHub for the latest release and downloads its .msi, for the processor of the computer (x64 or ARM64).
    2. Checks the download against the checksums of the release, and its signature when it has one.
    3. Installs the .msi without showing anything. It replaces an older version; the network
       configuration of the users stays as it is.

    The script can also be run by hand, in a PowerShell that is started as administrator.

    "Run this script using the logged-on credentials": No. Installing needs the system account.
    "Run script in 64-bit PowerShell": Yes.

    See doc/Deployment.md, chapter "Installing the latest release with Intune".
#>

# The name of the app: getgovroam, or geteduroam when you built that from the same code
$app = 'getgovroam'

# The repository on GitHub that has the releases
$repository = 'Manddje/getgovroam-windows'

# Only install a .msi with a valid signature. $false: an unsigned .msi is installed when its checksum is right;
# a .msi with a signature that is not valid is never installed
$requireSignature = $false

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

# The address of the latest release forwards to the address of its tag (.../releases/tag/v4.3.0).
# Reading that needs no API of GitHub, which only answers a limited number of times per hour per network
function Get-LatestTag {
    $request = [Net.HttpWebRequest]::Create("https://github.com/$repository/releases/latest")
    $request.Method = 'HEAD'
    $request.AllowAutoRedirect = $false
    $request.Timeout = 30000
    $request.UserAgent = "$app-intune"
    $response = $request.GetResponse()
    try { $location = $response.Headers['Location'] } finally { $response.Close() }

    if ("$location" -notmatch '/releases/tag/(v?\d+(\.\d+){1,3})$') {
        throw "GitHub did not tell the latest release of $repository"
    }
    return $Matches[1]
}

function Get-InstalledVersion {
    $programFiles = if ($env:ProgramW6432) { $env:ProgramW6432 } else { $env:ProgramFiles }
    $exe = "$programFiles\$app\$app.exe"
    if (-not (Test-Path $exe)) { return $null }

    $info = (Get-Item $exe).VersionInfo
    return [version]"$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)"
}

$work = Join-Path ([IO.Path]::GetTempPath()) "$app-install-$([guid]::NewGuid())"

try {
    $tag = Get-LatestTag
    $version = $tag.TrimStart('v')
    $parsed = [version]$version
    $latest = [version]"$($parsed.Major).$($parsed.Minor).$([Math]::Max($parsed.Build, 0))"

    $before = Get-InstalledVersion
    if ($before -and $before -ge $latest) {
        Write-Output "$app $before is installed, the latest release is $latest; nothing to do"
        exit 0
    }

    # The processor of the computer, also when this PowerShell runs as another kind of process
    $architecture = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment').PROCESSOR_ARCHITECTURE
    $name = switch ($architecture) {
        'AMD64' { "$app-$version.msi" }
        'ARM64' { "$app-$version-arm64.msi" }
        default { throw "There is no $app for a computer with processor $architecture" }
    }

    New-Item -ItemType Directory -Force $work | Out-Null
    $msi = Join-Path $work $name
    $sums = Join-Path $work 'SHA256SUMS.txt'
    $base = "https://github.com/$repository/releases/download/$tag"
    Invoke-WebRequest -Uri "$base/$name" -OutFile $msi -UseBasicParsing
    Invoke-WebRequest -Uri "$base/$app-$version-SHA256SUMS.txt" -OutFile $sums -UseBasicParsing

    # A line of the checksums: <sha256>  <file name>
    $expected = Get-Content $sums |
        Where-Object { $_ -match '^([0-9a-fA-F]{64})\s+\*?(.+)$' -and $Matches[2].Trim() -eq $name } |
        ForEach-Object { $Matches[1] } | Select-Object -First 1
    if (-not $expected) { throw "The release $tag has no checksum for $name" }
    $actual = (Get-FileHash $msi -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "The download of $name does not have the checksum of the release" }

    $signature = Get-AuthenticodeSignature $msi
    if ($signature.Status -ne 'Valid' -and ($requireSignature -or $signature.Status -ne 'NotSigned')) {
        throw "$name is not installed, its signature is $($signature.Status)"
    }

    $log = Join-Path $env:windir "Temp\$app-install.log"
    $process = Start-Process msiexec -ArgumentList '/i', "`"$msi`"", '/qn', '/norestart', '/l*v', "`"$log`"" -Wait -PassThru
    # 3010: installed, Windows wants to restart
    if ($process.ExitCode -notin 0, 3010) {
        throw "msiexec ended with exit code $($process.ExitCode), see $log"
    }

    $after = Get-InstalledVersion
    if (-not $after -or $after -lt $latest) {
        throw "after installing $name the installed version is $(if ($after) { $after } else { 'missing' }), see $log"
    }

    Write-Output "$app $after is installed$(if ($before) { ", it replaced $before" })$(if ($process.ExitCode -eq 3010) { '; Windows has to restart' })"
    exit 0
}
catch {
    Write-Output "The latest release of $app could not be installed: $($_.Exception.Message)"
    exit 1
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
