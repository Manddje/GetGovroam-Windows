<#
.SYNOPSIS
    Creates the .msi of an application from an already built (and signed) executable.

.DESCRIPTION
    The package for x64 is <app>.msi, for another platform it is <app>-<platform>.msi.
    The executable has to be built for the same platform.

.EXAMPLE
    build\New-Installer.ps1 -App getgovroam -Exe Govroam.App\bin\x64\Release\net48\getgovroam.exe -Output artifacts

.EXAMPLE
    build\New-Installer.ps1 -App getgovroam -Exe Govroam.App\bin\ARM64\Release\net48\getgovroam.exe -Platform arm64 -Output artifacts
#>
param(
    [Parameter(Mandatory)] [ValidateSet('geteduroam', 'getgovroam')] [string] $App,
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [string] $Output,
    [ValidateSet('x64', 'arm64', 'x86')] [string] $Platform = 'x64',
    # Start the application at logon for users that are not configured yet
    [switch] $AutoStart,
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

$creator = Join-Path $root "App.MsiCreator\bin\$Configuration\net48\App.MsiCreator.exe"
if (-not (Test-Path $creator)) {
    throw "$creator not found, build App.MsiCreator first"
}

# WixSharp needs the WiX tools, they come with the WixSharp.wix.bin package
if (-not $env:WIXSHARP_WIXDIR) {
    $packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
    $wix = Get-ChildItem (Join-Path $packages 'wixsharp.wix.bin\*\tools\bin') -Directory | Select-Object -Last 1
    if (-not $wix) {
        throw 'The WiX tools are not found, restore the packages of App.MsiCreator first'
    }
    $env:WIXSHARP_WIXDIR = $wix.FullName
}

$exePath = (Resolve-Path $Exe).Path
$outputPath = (New-Item -ItemType Directory -Force $Output).FullName
$name = if ($Platform -eq 'x64') { "$App.msi" } else { "$App-$Platform.msi" }
$result = Join-Path $outputPath $name
$arguments = @('create', '-t', "$App-installer.json", '-e', $exePath, '-p', $Platform)
if ($AutoStart) {
    $arguments += '--autostart'
}

# The template refers to its icon by name, and the .msi is written to the current folder
Push-Location (Join-Path $root "App.MsiCreator\Templates\$App")
try {
    Remove-Item "$App.msi" -ErrorAction SilentlyContinue
    # The creator waits for Enter when it is done, give it an empty input
    $null | & $creator @arguments | Out-Host
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path "$App.msi")) {
        throw "Creating $App.msi failed"
    }
    Move-Item "$App.msi" $result -Force
}
finally {
    Pop-Location
}

Write-Host "Created $result"
