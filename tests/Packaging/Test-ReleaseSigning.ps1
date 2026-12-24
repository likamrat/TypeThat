#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

# Exercise the release boundaries with local files only. Never import the signing module.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\..\..\packaging\ReleaseSigning.ps1"

function Expect-Rejection([scriptblock] $Action, [string] $Reason) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike "$Reason*") { throw }
        return
    }
    throw "Expected rejection: $Reason"
}

$event = $env:GITHUB_EVENT_NAME
$ref = $env:GITHUB_REF
try {
    $env:GITHUB_EVENT_NAME = 'push'
    $env:GITHUB_REF = 'refs/heads/main'
    Expect-Rejection { Assert-ReleaseEnvironment } 'Use the manual'
    $env:GITHUB_EVENT_NAME = 'workflow_dispatch'
    $env:GITHUB_REF = 'refs/tags/main'
    Expect-Rejection { Assert-ReleaseEnvironment } 'Use the manual'
}
finally {
    $env:GITHUB_EVENT_NAME = $event
    $env:GITHUB_REF = $ref
}

$stage = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))
try {
    $publish = New-Item -ItemType Directory -Path "$stage\publish"
    $app = 'TypeThat.exe', 'TypeThat.dll', 'TypeThat.Core.dll', 'TypeThat.Data.dll', 'TypeThat.Windows.dll'
    $native = 'TypeThatSetup.dll', 'StartupCleanup.dll'
    foreach ($name in $app + 'TypeThat.pri' + 'TypeThat.Other.dll' + 'coreclr.dll') {
        Set-Content -LiteralPath "$publish\$name" -Value $name
    }
    foreach ($name in $native + 'SetupTests.exe') {
        Set-Content -LiteralPath "$stage\$name" -Value $name
    }
    $files = @(Get-ReleaseBinaries -Publish $publish.FullName -Stage $stage.FullName)
    $expected = @($app | ForEach-Object { "$publish\$_" }) + @($native | ForEach-Object { "$stage\$_" })
    if (Compare-Object $expected $files) { throw 'Unexpected signing targets.' }

    $msi = "$stage\TypeThat-1.0.0-win-x64.msi"
    Set-Content -LiteralPath $msi -Value 'final package bytes'
    Write-ReleaseHashes -Binaries $files -Msi $msi
    $sums = Get-Content -LiteralPath "$stage\SHA256SUMS"
    $expectedSums = foreach ($file in $expected + $msi) {
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([IO.File]::ReadAllBytes($file)))
        "$digest  $([IO.Path]::GetFileName($file))"
    }
    if ((Compare-Object $expectedSums $sums) -or (Get-Content -LiteralPath "$msi.sha256") -cne $expectedSums[-1]) {
        throw 'The release checksums do not match the final files.'
    }
    # Both architectures share one list, and their app files have the same names.
    $arm64 = "$stage\TypeThat-1.0.0-win-arm64.msi"
    Set-Content -LiteralPath $arm64 -Value 'final ARM64 package bytes'
    Write-ReleaseHashes -Binaries $files -Msi $arm64
    $names = (Get-Content -LiteralPath "$stage\SHA256SUMS") -replace '^[0-9A-F]{64}  '
    if (Compare-Object (@($app + $native | ForEach-Object { "arm64/$_" }) + 'TypeThat-1.0.0-win-arm64.msi') $names) {
        throw 'The ARM64 checksums need their own names.'
    }

    # No certificate or private key is required to check the publisher and timestamp policy.
    $certificate = [pscustomobject]@{ Publisher = 'Lior Kamrat' }
    $certificate | Add-Member ScriptMethod GetNameInfo { $this.Publisher }
    $evidence = [pscustomobject]@{
        Path = $msi
        Status = 'Valid'
        SignatureType = 'Authenticode'
        SignerCertificate = $certificate
        TimeStamperCertificate = $true
    }
    Assert-ReleaseSignature $evidence
    $certificate.Publisher = 'Lior Kamrat Other'
    Expect-Rejection { Assert-ReleaseSignature $evidence } 'Expected a valid timestamped signature'
    $certificate.Publisher = 'Lior Kamrat'
    $evidence.TimeStamperCertificate = $null
    Expect-Rejection { Assert-ReleaseSignature $evidence } 'Expected a valid timestamped signature'
    $evidence.TimeStamperCertificate = $true
    $evidence.Status = 'HashMismatch'
    Expect-Rejection { Assert-ReleaseSignature $evidence } 'Expected a valid timestamped signature'
}
finally {
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}
