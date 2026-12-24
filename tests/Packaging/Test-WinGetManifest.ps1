#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\..\..\packaging\WinGet.ps1"

function Expect-Rejection([scriptblock] $Action, [string] $Reason) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike "$Reason*") { throw }
        return
    }
    throw "Expected rejection: $Reason"
}

# Exercise a later version without downloading a release or using a submission credential.
$commit = 'a' * 40
$msi = 'TypeThat-2.3.4-win-x64.msi'
$url = 'https://github.com/likamrat/TypeThat/releases/download/v2.3.4'
$published = @{
    tag_name = 'v2.3.4'
    id = 42
    published_at = '2026-12-18T12:00:00Z'
    target_commitish = $commit
    draft = $false
    prerelease = $false
    assets = foreach ($name in $msi, "$msi.sha256", 'SHA256SUMS') {
        [pscustomobject]@{
            name = $name
            state = 'uploaded'
            browser_download_url = "$url/$name"
            digest = if ($name -eq $msi) { 'sha256:' + ('ab' * 32) } else { 'sha256:' + ('cd' * 32) }
        }
    }
}
foreach ($tag in 'main', 'v2.3.4-rc1', 'v02.3.4', "v2.3.4`n", 'v2.3.4/../main') {
    Expect-Rejection { Get-WinGetVersion $tag } 'Expected a stable'
}
Expect-Rejection { Resolve-WinGetRelease v2.3.4 $published ('b' * 40) } 'Expected a published'
$published.prerelease = $true
Expect-Rejection { Resolve-WinGetRelease v2.3.4 $published $commit } 'Expected a published'
$published.prerelease = $false
$release = Resolve-WinGetRelease v2.3.4 $published $commit
$published.assets[0].digest = 'sha256:' + ('ff' * 32)
if ((Resolve-WinGetRelease v2.3.4 $published $commit).Identity -ceq $release.Identity) {
    throw 'A changed installer must invalidate the approved release identity.'
}
$published.assets[0].browser_download_url = "https://github.com/likamrat/TypeThat/releases/latest/download/$msi"
Expect-Rejection { Resolve-WinGetRelease v2.3.4 $published $commit } 'Missing or invalid release asset'

# Accept v1.0.0 before and after its files are replaced, but never a mix or an older installer.
$older = '5e858eb6fe83500b189a46370bbba88252d4f314', '8627CDB66B9E3B5D146F2E7E9F3738265C26BF5532BA157D19892905B6318040'
$current = 'ff2515e901dfd0fc2a06767800f14bda2e1c7e70', '2CFBD7F035C0166D321CAA11943BAA593C9514D47FA4EE7DAF4020AEC0725AD3'
$replacement = 'd899154cc471bf55e0f45e03bad595c512535a91', '5A3DAD56ABAEF2EFE88F5E3A51297BC1C91D5696B6EB89E2B757297902A35E53'
function Resolve-FirstRelease([string] $Commit, [string] $Hash) {
    $name = 'TypeThat-1.0.0-win-x64.msi'
    $first = $published.Clone()
    $first.tag_name = 'v1.0.0'
    $first.target_commitish = $Commit
    $first.assets = foreach ($file in $name, "$name.sha256", 'SHA256SUMS') {
        [pscustomobject]@{
            name = $file
            state = 'uploaded'
            browser_download_url = "https://github.com/likamrat/TypeThat/releases/download/v1.0.0/$file"
            digest = 'sha256:' + $(if ($file -eq $name) { $Hash.ToLowerInvariant() } else { 'cd' * 32 })
        }
    }
    Resolve-WinGetRelease v1.0.0 $first $Commit
}
$null = Resolve-FirstRelease @current
$null = Resolve-FirstRelease @replacement
Expect-Rejection { Resolve-FirstRelease @older } 'Unexpected v1.0.0'
Expect-Rejection { Resolve-FirstRelease $current[0] $replacement[1] } 'Unexpected v1.0.0'
Expect-Rejection { Resolve-FirstRelease $replacement[0] $current[1] } 'Unexpected v1.0.0'
Expect-Rejection { Resolve-FirstRelease $commit $replacement[1] } 'Unexpected v1.0.0'

$hash = 'AB' * 32
$line = "$hash  $msi"
Assert-WinGetChecksums $release $line @("$hash  TypeThat.exe", $line)
Expect-Rejection { Assert-WinGetChecksums $release "$hash  other.msi" $line } 'The MSI must match'
Expect-Rejection { Assert-WinGetChecksums $release $line @($line, $line) } 'The MSI must match'
Expect-Rejection { Assert-WinGetChecksums $release $line "$('C' * 64)  $msi" } 'The MSI must match'

$installer = @{
    ProductName = 'TypeThat'
    Manufacturer = 'Lior Kamrat'
    ProductVersion = '2.3.4'
    ProductCode = '{1294D1DC-2A7A-47D2-AEFC-2C64334A31A7}'
    UpgradeCode = '{AD2B5370-1FE7-4645-B7A3-7C381E2AE751}'
    Template = 'x64;0'
    Producer = 'WiX Toolset (5.0.2.0)'
}
$stage = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))
try {
    foreach ($field in 'Template', 'ALLUSERS', 'ProductVersion', 'Manufacturer', 'ProductCode', 'UpgradeCode') {
        $invalid = $installer.Clone()
        $invalid[$field] = '1'
        Expect-Rejection { Write-WinGetManifest $release $invalid $stage.FullName } 'Expected the matching'
    }
    $folder = Write-WinGetManifest $release $installer $stage.FullName
    $files = Get-ChildItem -LiteralPath "$stage\manifests\l\LiorKamrat\TypeThat\2.3.4"
    $types = @{ '' = 'version'; '.locale.en-US' = 'defaultLocale'; '.installer' = 'installer' }
    if ($files.Count -ne 3) { throw 'Expected exactly three manifest files.' }
    foreach ($suffix in $types.Keys) {
        $lines = Get-Content -LiteralPath "$folder\LiorKamrat.TypeThat$suffix.yaml"
        foreach ($field in 'PackageIdentifier: LiorKamrat.TypeThat', 'PackageVersion: 2.3.4', "ManifestType: $($types[$suffix])") {
            if ($lines -cnotcontains $field) { throw "Missing manifest field: $field" }
        }
    }
    $lines = Get-Content -LiteralPath "$folder\LiorKamrat.TypeThat.installer.yaml"
    foreach ($field in 'InstallerType: wix', 'Scope: user', '- Architecture: x64', "  InstallerUrl: $url/$msi",
        "  InstallerSha256: $hash", "  ProductCode: '$($installer.ProductCode)'", "  - UpgradeCode: '$($installer.UpgradeCode)'") {
        if ($lines -cnotcontains $field) { throw "Incorrect installer field: $field" }
    }
}
finally {
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}

# Read the version from releases made before and after the app moved to src.
$stage = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))
Push-Location $stage
try {
    git init --quiet
    foreach ($layout in @{ standalone = '1.0.0' }, @{ src = '2.3.4' }, @{ src = '2.3.4'; standalone = '1.0.0' }, @{}) {
        Get-ChildItem | Remove-Item -Recurse -Force
        foreach ($folder in $layout.Keys) {
            $app = New-Item -ItemType Directory -Path "$folder\TypeThat.App"
            "<Project><PropertyGroup><Version>$($layout[$folder])</Version></PropertyGroup></Project>" |
                Set-Content -LiteralPath "$app\TypeThat.App.csproj"
        }
        git add --all
        $tree = git write-tree
        if ($LASTEXITCODE) { throw 'Could not prepare the sample release.' }
        if ($layout.Count -ne 1) {
            Expect-Rejection { Get-ReleaseProjectVersion $tree } 'Expected one TypeThat app project'
        }
        elseif ((Get-ReleaseProjectVersion $tree) -cne @($layout.Values)[0]) { throw 'Incorrect tagged project version.' }
    }
}
finally {
    Pop-Location
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}

# Keep GitHub reads local, including the case where the search can't rule out an open PR.
& {
    function Invoke-WebRequest { @{ StatusCode = $status } }
    function Invoke-RestMethod { @{ incomplete_results = $incomplete; total_count = $count } }
    $status, $incomplete, $count = 404, $false, 0
    Assert-WinGetSubmissionAvailable v2.3.4
    $count = 1
    Expect-Rejection { Assert-WinGetSubmissionAvailable v2.3.4 } 'Check open TypeThat'
    $incomplete, $count = $true, 0
    Expect-Rejection { Assert-WinGetSubmissionAvailable v2.3.4 } 'Check open TypeThat'
    $status = 200
    Expect-Rejection { Assert-WinGetSubmissionAvailable v2.3.4 } 'WinGet already contains'
    $status = 403
    Expect-Rejection { Assert-WinGetSubmissionAvailable v2.3.4 } 'Could not check the WinGet version'
}

# Workflow logs are public, so a failed submission must stop without showing what the tool or GitHub said.
$stage = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))
$token = $env:WINGET_CREATE_GITHUB_TOKEN
try {
    $tool = "$stage\tool.cmd"
    function Submit-Sample([string[]] $Commands) {
        "@echo off", 'echo called>>"%~dp0calls.txt"', $Commands | ForEach-Object { $_ } | Set-Content -LiteralPath $tool -Encoding ascii
        $shown = try { Submit-WinGetManifest $tool $stage.FullName *>&1 | Out-String } catch { "stopped: $($_.Exception.Message)" }
        if ($shown -match 'private-|token|expire|SSO|offline-sample') { throw "The submission showed private details: $shown" }
        $shown.Trim()
    }

    $opened = 'echo Pull request can be found here: https://github.com/microsoft/winget-pkgs/pull/42'
    $env:WINGET_CREATE_GITHUB_TOKEN = ' '
    if ((Submit-Sample $opened) -notlike "stopped: Publishing isn't set up.*" -or (Test-Path "$stage\calls.txt")) {
        throw 'Expected a neutral rejection before running the tool.'
    }
    $env:WINGET_CREATE_GITHUB_TOKEN = 'offline-sample'
    if ((Submit-Sample 'echo private-note', $opened) -cne 'Opened https://github.com/microsoft/winget-pkgs/pull/42') {
        throw 'Expected only the pull request link.'
    }
    foreach ($failure in @('echo private-output', 'echo private-error 1>&2', 'exit /b 1'), @($opened, 'exit /b 1'), @('echo private-output')) {
        if ((Submit-Sample $failure) -notlike "stopped: Publishing didn't finish.*") { throw 'Expected a neutral failure.' }
    }
}
finally {
    $env:WINGET_CREATE_GITHUB_TOKEN = $token
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}
