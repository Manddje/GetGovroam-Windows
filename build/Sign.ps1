<#
.SYNOPSIS
    Signs files with the code signing certificate from the environment.

.DESCRIPTION
    SIGNING_CERTIFICATE           the certificate with its private key (.pfx), base64 encoded
    SIGNING_CERTIFICATE_PASSWORD  the password of the .pfx

    Without SIGNING_CERTIFICATE nothing is signed, so builds without access to the certificate keep working.
#>
param(
    [Parameter(Mandatory)] [string[]] $Path,
    [string] $TimestampUrl = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'

if (-not $env:SIGNING_CERTIFICATE) {
    Write-Host "No signing certificate available, not signing: $($Path -join ', ')"
    return
}

$signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" |
    Sort-Object { [version] $_.Directory.Parent.Name } |
    Select-Object -Last 1
if (-not $signtool) {
    throw 'signtool.exe not found, install the Windows SDK signing tools'
}

$pfx = Join-Path ([IO.Path]::GetTempPath()) "$([guid]::NewGuid()).pfx"
try {
    [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:SIGNING_CERTIFICATE))

    foreach ($file in $Path) {
        & $signtool.FullName sign /f $pfx /p $env:SIGNING_CERTIFICATE_PASSWORD `
            /fd sha256 /tr $TimestampUrl /td sha256 $file | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw "Signing $file failed"
        }
    }
}
finally {
    Remove-Item $pfx -Force -ErrorAction SilentlyContinue
}
