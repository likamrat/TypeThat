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
$original = '60272152625c1af2a04a28f19d6b579b005aa57f', 'C3055CD4CB52AA148584F0C0BE607F4294ABCBB8397B7DDFC71D30C6D5A47C0B'
$current = 'a6c27cfe0aba2371e45747cf019514dfb7e2dc80', '03E993D64F8151B18568CCDF3D88848CD24540DABAF140C6698E0F9997B95ACC'
$replacement = '88f00f58df1bd609b7746d39c278b8c2f3f56637', '2732181F295A5CC90C5731798CEE8CE5A363EE5D112ECAB9E6F8FEC2DBB3661F'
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
Expect-Rejection { Resolve-FirstRelease @original } 'Unexpected v1.0.0'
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

& {
    $calls = [Collections.Generic.List[string]]::new()
    $user = @{ StatusCode = 200; Headers = @{ 'X-OAuth-Scopes' = @('read:user, public_repo') } }
    $repo = @{ StatusCode = 200; Headers = @{}; Content = 'private-response' }
    function Invoke-WebRequest($Uri, $Headers, $Method) {
        $calls.Add("$Method $Uri")
        if ($Headers.Authorization -cne 'Bearer offline-sample') { throw 'Missing authentication' }
        if ($Uri -eq 'https://api.github.com/user') { return $user }
        if ($repo.StatusCode -eq 0) { throw [Net.Http.HttpRequestException]::new('private-error') }
        return $repo
    }

    function Check-Warning([string] $Expected, [string] $Token = 'offline-sample') {
        $result = Get-WinGetAuthenticationWarning $Token
        if ($result -notlike $Expected -or $result -match 'offline-sample|private-|[\r\n]') {
            throw "Expected a sanitized WinGet warning matching $Expected."
        }
    }

    Check-Warning '*missing*' ' '
    if ($calls.Count) { throw 'A missing token must not reach GitHub.' }
    if (Get-WinGetAuthenticationWarning 'offline-sample') { throw 'Unexpected authentication warning.' }
    if (($calls -join ';') -cne 'GET https://api.github.com/user;GET https://api.github.com/repos/microsoft/winget-pkgs') {
        throw 'Expected only authenticated identity and repository reads.'
    }
    $user.StatusCode = 401
    Check-Warning '*expired*'
    $user.StatusCode = 200
    $user.Headers.Clear()
    Check-Warning '*could not verify token scopes*'
    $user.Headers['X-OAuth-Scopes'] = 'read:user'
    Check-Warning '*public_repo*'
    $user.Headers['X-OAuth-Scopes'] = 'public_repo'
    $repo.StatusCode = 403
    $repo.Headers['X-GitHub-SSO'] = @('required; url=private-authorization-url')
    Check-Warning '*authorize*SSO*'
    $repo.Headers.Clear()
    foreach ($status in 403, 404, 429, 503, 0) {
        $repo.StatusCode = $status
        Check-Warning '*could not verify*'
    }
    $repo.StatusCode = 200
    $user.Headers['GitHub-Authentication-Token-Expiration'] = 'private-date'
    Check-Warning '*could not verify the expiration*'
    $user.Headers['GitHub-Authentication-Token-Expiration'] = [DateTime]::UtcNow.AddDays(2).ToString('yyyy-MM-dd HH:mm:ss UTC')
    Check-Warning '*expires*'
    $user.Headers['GitHub-Authentication-Token-Expiration'] = [DateTime]::UtcNow.AddDays(10).ToString('yyyy-MM-dd HH:mm:ss UTC')
    if (Get-WinGetAuthenticationWarning 'offline-sample') { throw 'Unexpected early expiration warning.' }
}
