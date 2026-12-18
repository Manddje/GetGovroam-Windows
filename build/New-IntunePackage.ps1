<#
.SYNOPSIS
    Wraps an .msi in an .intunewin file, the format Intune takes for a Windows app (Win32).

.DESCRIPTION
    Uses the Microsoft Win32 Content Prep Tool (IntuneWinAppUtil.exe). When no tool is given it is
    downloaded from Microsoft's repository, and only used when it is signed by Microsoft.

.EXAMPLE
    build\New-IntunePackage.ps1 -Msi artifacts\getgovroam.msi -Output artifacts
#>
param(
    [Parameter(Mandatory)] [string] $Msi,
    [Parameter(Mandatory)] [string] $Output,
    # Path of an IntuneWinAppUtil.exe you already have
    [string] $Tool,
    # The release of the tool to download
    [string] $ToolVersion = 'v1.8.6'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$msiFile = Get-Item $Msi
$outputPath = (New-Item -ItemType Directory -Force $Output).FullName
$work = Join-Path ([IO.Path]::GetTempPath()) "intunewin-$([guid]::NewGuid())"
New-Item -ItemType Directory -Force (Join-Path $work 'source') | Out-Null

try {
    if (-not $Tool) {
        $Tool = Join-Path $work 'IntuneWinAppUtil.exe'
        $url = "https://github.com/microsoft/Microsoft-Win32-Content-Prep-Tool/raw/$ToolVersion/IntuneWinAppUtil.exe"
        Invoke-WebRequest -Uri $url -OutFile $Tool -UseBasicParsing
    }

    $signature = Get-AuthenticodeSignature $Tool
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') {
        throw "$Tool is not signed by Microsoft ($($signature.Status)), not using it"
    }

    # The tool packages everything in the source folder, so that holds the installer only
    Copy-Item $msiFile.FullName (Join-Path $work 'source')
    $result = Join-Path $outputPath "$($msiFile.BaseName).intunewin"
    Remove-Item $result -ErrorAction SilentlyContinue

    & $Tool -c (Join-Path $work 'source') -s $msiFile.Name -o $outputPath -q | Out-Host
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $result)) {
        throw "Creating $result failed"
    }

    Write-Host "Created $result"
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
