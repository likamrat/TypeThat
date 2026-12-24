#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

# Pass the original release files to check that changed copies are rejected.
param([string] $BaselineDirectory)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\UpgradeChecks.ps1"

function Expect-Rejection([scriptblock] $Action, [string] $Reason) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike "$Reason*") { throw }
        return
    }
    throw "Expected rejection: $Reason"
}

Assert-UpgradeSource push refs/heads/main
Assert-UpgradeSource workflow_dispatch refs/heads/main
$pr = @{ head = @{ repo = @{ full_name = 'likamrat/TypeThat' } }; base = @{ ref = 'main' } }
Assert-UpgradeSource pull_request refs/pull/1/merge $pr
Expect-Rejection { Assert-UpgradeSource pull_request_target refs/heads/main $pr } 'Expected main'
$pr.head.repo.full_name = 'fork/TypeThat'
Expect-Rejection { Assert-UpgradeSource pull_request refs/pull/1/merge $pr } 'Expected main'
Expect-Rejection { Assert-UpgradeSource workflow_dispatch refs/heads/other } 'Expected main'
Expect-Rejection { Assert-UpgradeBaseline "$PSScriptRoot\Test-Upgrade.ps1" } 'Unexpected v1.0.0 baseline'

if ($BaselineDirectory) {
    $copy = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))
    try {
        $msi = "$copy\TypeThat-1.0.0-win-x64.msi"
        Copy-Item -LiteralPath "$BaselineDirectory\SHA256SUMS" -Destination $copy
        Copy-Item -Path "$BaselineDirectory\TypeThat-1.0.0-win-x64.msi*" -Destination $copy
        $null = Assert-UpgradeBaseline $msi
        foreach ($case in @("$copy\SHA256SUMS", 'checksum files'), @("$msi.sha256", 'checksum files'), @($msi, 'baseline')) {
            $length = (Get-Item -LiteralPath $case[0]).Length
            [IO.File]::AppendAllText($case[0], ' ')
            Expect-Rejection { Assert-UpgradeBaseline $msi } "Unexpected v1.0.0 $($case[1])"
            $file = [IO.File]::OpenWrite($case[0])
            try { $file.SetLength($length) } finally { $file.Dispose() }
        }
        $null = Assert-UpgradeBaseline $msi
    }
    finally {
        Remove-Item -LiteralPath $copy.FullName -Recurse -Force
    }
}

if ((Get-UpgradeVersion 1.0.0 1.0.0) -cne '1.0.1' -or (Get-UpgradeVersion 1.0.10 1.0.9) -cne '1.0.10') {
    throw 'Only an unchanged version should get a synthetic patch.'
}
Expect-Rejection { Get-UpgradeVersion 1.0.9 1.0.10 } 'Refusing'
Expect-Rejection { Get-UpgradeVersion 1.0.65534 1.0.65534 } 'No higher'
foreach ($invalid in '1.0','1.0.0.1','1.0.0-rc','256.0.0','1.256.0','1.0.65535') {
    Expect-Rejection { Get-UpgradeVersion $invalid 1.0.0 } 'Invalid three-part'
}

$old = '{B05A04EE-16CC-4177-8E1D-7A86ED513E74}'
$pair = @{
    PreviousVersion = '1.0.0'
    Version = '1.0.1'
    UpgradeCode = '{AD2B5370-1FE7-4645-B7A3-7C381E2AE751}'
    PreviousProductCode = $old
    ProductCode = '{1294D1DC-2A7A-47D2-AEFC-2C64334A31A7}'
}
Assert-UpgradePair $pair 1.0.1
$stage = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))
try {
    $manifest = "$stage\upgrade.json"
    $revision = 'a' * 40
    $record = $pair + @{
        Revision = $revision
        SourceVersion = '1.0.0'
        PreviousMsi = 'TypeThat-1.0.0-win-x64.msi'
        Msi = '..\TypeThat-1.0.1-win-x64.msi'
    }
    $record | ConvertTo-Json | Set-Content -LiteralPath $manifest
    $digest = (Get-FileHash -LiteralPath $manifest).Hash
    Expect-Rejection { Read-UpgradePair $stage $stage $digest $revision x64 } 'Unexpected upgrade revision or installer names'
    $record.Msi = 'TypeThat-1.0.1-win-x64.msi'
    $record | ConvertTo-Json | Set-Content -LiteralPath $manifest
    Expect-Rejection { Read-UpgradePair $stage $stage $digest $revision x64 } 'Upgrade manifest digest mismatch'
    $digest = (Get-FileHash -LiteralPath $manifest).Hash
    $null = New-Item -ItemType File -Path "$stage\$($record.PreviousMsi)"
    Expect-Rejection { Read-UpgradePair $stage $stage $digest $revision arm64 } 'Unexpected upgrade revision or installer names'
    Expect-Rejection { Read-UpgradePair $stage $stage $digest $revision x64 } 'Unexpected v1.0.0 baseline'
}
finally {
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}

$pair.Version = '1.0.0'
Expect-Rejection { Assert-UpgradePair $pair 1.0.0 } 'Expected a strictly newer'
$pair.Version = '1.0.1'
$pair.ProductCode = $old
Expect-Rejection { Assert-UpgradePair $pair 1.0.1 } 'Expected a strictly newer'
$detected = "Property(S): WIX_UPGRADE_DETECTED = $old"
$removed = 'Action ended 12:34:56: RemoveExistingProducts. Return value 1.'
Assert-UpgradeLog "$detected`r`n$removed" $old
Expect-Rejection { Assert-UpgradeLog $detected $old } 'No successful removal'
Expect-Rejection { Assert-UpgradeLog $removed $old } 'No successful removal'
Expect-Rejection { Assert-UpgradeLog "$detected`n$removed" $pair.UpgradeCode } 'No successful removal'

$command = '"C:\Sample folder\TypeThat\TypeThat.exe" --background'
$enabled = [pscustomobject]@{ TypeThat = $command }
Assert-StartupValue $null $null
Assert-StartupValue $enabled $null $command
Expect-Rejection { Assert-StartupValue $enabled $null } 'Unexpected startup registration'
Expect-Rejection { Assert-StartupValue $null $null $command } 'The startup command changed'
Expect-Rejection { Assert-StartupValue $enabled $enabled $command } 'Unexpected startup approval'
