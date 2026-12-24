#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

. "$PSScriptRoot\..\..\packaging\WinGet.ps1"

function Get-UpgradeVersion([string] $Source, [string] $Baseline) {
    foreach ($value in $Source, $Baseline) {
        $version = $null
        if (![version]::TryParse($value, [ref]$version) -or $version.ToString() -cne $value -or
            $version.Build -lt 0 -or $version.Revision -ne -1 -or
            $version.Major -gt 255 -or $version.Minor -gt 255 -or $version.Build -gt 65534) {
            throw "Invalid three-part MSI and assembly version: $value"
        }
    }
    if ([version]$Source -lt [version]$Baseline) { throw 'Refusing to hide a version regression.' }
    if ($Source -ne $Baseline) { return $Source }
    # The .NET assembly version reserves 65535. Never wrap or use a fourth MSI field.
    if ($version.Build -eq 65534) { throw 'No higher test patch version is available.' }
    "$($version.Major).$($version.Minor).$($version.Build + 1)"
}

function Assert-UpgradeSource([string] $EventName, [string] $Ref, $PullRequest) {
    if ($EventName -eq 'pull_request') {
        if ($PullRequest.head.repo.full_name -ceq 'likamrat/TypeThat' -and $PullRequest.base.ref -ceq 'main') { return }
    }
    elseif ($EventName -in 'push','workflow_dispatch' -and $Ref -ceq 'refs/heads/main') { return }
    throw 'Expected main or a same-repository pull request to main.'
}

function Assert-UpgradeRunner([string] $Architecture) {
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:GITHUB_REPOSITORY -cne 'likamrat/TypeThat' -or
        $env:GITHUB_JOB -cne 'upgrade' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted' -or
        $env:RUNNER_OS -cne 'Windows' -or $env:RUNNER_ARCH -cne $Architecture.ToUpperInvariant() -or ![Environment]::Is64BitProcess) {
        throw 'Run only in the disposable GitHub-hosted TypeThat upgrade job for the chosen architecture.'
    }
    $event = Get-Content -LiteralPath $env:GITHUB_EVENT_PATH -Raw | ConvertFrom-Json
    Assert-UpgradeSource $env:GITHUB_EVENT_NAME $env:GITHUB_REF $event.pull_request
}

function Assert-UpgradeBaseline([string] $Msi) {
    $name = 'TypeThat-1.0.0-win-x64.msi'
    $hash = 'C3055CD4CB52AA148584F0C0BE607F4294ABCBB8397B7DDFC71D30C6D5A47C0B'
    if ((Split-Path -Leaf $Msi) -cne $name -or (Get-FileHash -LiteralPath $Msi).Hash -cne $hash) {
        throw 'Unexpected v1.0.0 baseline.'
    }
    $sumsPath = Join-Path (Split-Path $Msi) 'SHA256SUMS'
    if ((Get-FileHash -LiteralPath $sumsPath).Hash -cne '8FDD23AAE6C0A2596128B22AD15676350C4561B576B20A674FABDAEF3A708201' -or
        (Get-FileHash -LiteralPath "$Msi.sha256").Hash -cne 'C3AFA6A840C3C0C2CBA54E612D7151FE513B02E989E619164750C297F013943E') {
        throw 'Unexpected v1.0.0 checksum files.'
    }
    $sums = Get-Content -LiteralPath $sumsPath
    Assert-WinGetChecksums @{ Msi = $name; Hashes = @{ $name = $hash } } (Get-Content -LiteralPath "$Msi.sha256") $sums
    Assert-ReleaseSignature (Get-AuthenticodeSignature -LiteralPath $Msi)
    $exe = @($sums | Where-Object { $_ -cmatch '^[0-9A-F]{64}  TypeThat\.exe$' })
    if ($exe.Count -ne 1) { throw 'Expected one signed TypeThat.exe checksum.' }
    $exe[0].Substring(0, 64)
}

function Assert-UpgradePair($Pair, [string] $ExpectedVersion) {
    if ($Pair.PreviousVersion -cne '1.0.0' -or $Pair.Version -cne $ExpectedVersion -or
        [version]$Pair.Version -le [version]$Pair.PreviousVersion -or !$Pair.ProductCode -or
        !$Pair.PreviousProductCode -or $Pair.ProductCode -eq $Pair.PreviousProductCode -or
        $Pair.UpgradeCode -ne '{AD2B5370-1FE7-4645-B7A3-7C381E2AE751}') {
        throw 'Expected a strictly newer related TypeThat product, not repair or replacement.'
    }
}

function Read-UpgradePair([string] $BaselineDirectory, [string] $CandidateDirectory, [string] $ManifestSha256, [string] $Revision, [string] $Architecture) {
    $manifest = Join-Path $CandidateDirectory 'upgrade.json'
    if ((Get-FileHash -LiteralPath $manifest).Hash -cne $ManifestSha256) { throw 'Upgrade manifest digest mismatch.' }
    $pair = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    $version = Get-UpgradeVersion $pair.SourceVersion '1.0.0'
    Assert-UpgradePair $pair $version
    if ($Revision -cnotmatch '^[0-9a-f]{40}\z' -or $pair.Revision -cne $Revision -or
        $pair.PreviousMsi -cne 'TypeThat-1.0.0-win-x64.msi' -or $pair.Msi -cne "TypeThat-$version-win-$Architecture.msi") {
        throw 'Unexpected upgrade revision or installer names.'
    }
    $pair.PreviousMsi = Join-Path $BaselineDirectory $pair.PreviousMsi
    $pair.Msi = Join-Path $CandidateDirectory $pair.Msi
    if ((Assert-UpgradeBaseline $pair.PreviousMsi) -cne $pair.PreviousExeSha256 -or
        (Get-FileHash -LiteralPath $pair.PreviousMsi).Hash -cne $pair.PreviousSha256 -or
        (Get-FileHash -LiteralPath $pair.Msi).Hash -cne $pair.Sha256) { throw 'The prepared upgrade inputs changed.' }
    $pair
}

function Assert-UpgradeLog([string] $Log, [string] $PreviousProductCode) {
    $code = [regex]::Escape($PreviousProductCode)
    if ($Log -notmatch "WIX_UPGRADE_DETECTED[^\r\n]*$code" -or
        $Log -notmatch 'Action ended [^\r\n]*: RemoveExistingProducts\. Return value 1\.') {
        throw 'No successful removal of the detected previous product in the upgrade log.'
    }
}

function Assert-StartupValue($RunEntry, $ApprovedEntry, [string] $Expected) {
    if ($Expected) {
        if ($RunEntry.TypeThat -cne $Expected) { throw 'The startup command changed.' }
    }
    elseif ($RunEntry -and $RunEntry.PSObject.Properties['TypeThat']) { throw 'Unexpected startup registration.' }
    if ($ApprovedEntry -and $ApprovedEntry.PSObject.Properties['TypeThat']) { throw 'Unexpected startup approval.' }
}
