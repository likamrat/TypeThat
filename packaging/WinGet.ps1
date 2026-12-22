#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

. "$PSScriptRoot\ReleaseSigning.ps1"

function Get-WinGetVersion([string] $Tag) {
    if ($Tag -cnotmatch '^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z') {
        throw 'Expected a stable TypeThat tag such as v1.0.0.'
    }
    $Tag.Substring(1)
}

function Resolve-WinGetRelease([string] $Tag, $Release, [string] $Commit) {
    $version = Get-WinGetVersion $Tag
    if ($Release.tag_name -cne $Tag -or !$Release.id -or !$Release.published_at -or
        $Release.draft -ne $false -or $Release.prerelease -ne $false -or
        $Commit -cnotmatch '^[0-9a-f]{40}\z' -or $Release.target_commitish -cne $Commit) {
        throw 'Expected a published stable release targeting the exact tagged commit.'
    }

    $msi = "TypeThat-$version-win-x64.msi"
    $url = "https://github.com/likamrat/TypeThat/releases/download/$Tag"
    $hashes = [ordered]@{}
    foreach ($name in $msi, "$msi.sha256", 'SHA256SUMS') {
        $asset = @($Release.assets | Where-Object name -CEQ $name)
        if ($asset.Count -ne 1 -or $asset[0].state -cne 'uploaded' -or
            $asset[0].browser_download_url -cne "$url/$name" -or
            $asset[0].digest -cnotmatch '^sha256:([0-9a-f]{64})\z') {
            throw "Missing or invalid release asset: $name"
        }
        $hashes[$name] = $Matches[1].ToUpperInvariant()
    }

    # GitHub doesn't lock v1.0.0. Accept only the last two signed installers, each with its own
    # source commit, so the release can be replaced or rolled back.
    $known = @{
        'a6c27cfe0aba2371e45747cf019514dfb7e2dc80' = '03E993D64F8151B18568CCDF3D88848CD24540DABAF140C6698E0F9997B95ACC'
        '88f00f58df1bd609b7746d39c278b8c2f3f56637' = '2732181F295A5CC90C5731798CEE8CE5A363EE5D112ECAB9E6F8FEC2DBB3661F'
    }
    if ($Tag -ceq 'v1.0.0' -and $hashes[$msi] -cne $known[$Commit]) {
        throw 'Unexpected v1.0.0 commit or installer.'
    }
    [pscustomobject]@{
        Version = $version
        Commit = $Commit
        Msi = $msi
        Url = $url
        Hashes = $hashes
        Identity = "$($Release.id):${Commit}:$($hashes.Values -join ':')"
    }
}

function Get-WinGetRelease([string] $Tag) {
    $null = Get-WinGetVersion $Tag
    $api = 'https://api.github.com/repos/likamrat/TypeThat'
    $release = Invoke-RestMethod "$api/releases/tags/$Tag"
    $commit = Invoke-RestMethod "$api/commits/refs/tags/$Tag"
    Resolve-WinGetRelease $Tag $release $commit.sha
}

function Read-WinGetInstaller([string] $Path) {
    $database = (New-Object -ComObject WindowsInstaller.Installer).OpenDatabase($Path, 0)
    $summary = $database.SummaryInformation(0)
    $properties = @{}
    $view = $database.OpenView('SELECT `Property`, `Value` FROM `Property`')
    try {
        [void]$view.Execute()
        while ($row = $view.Fetch()) { $properties[$row.StringData(1)] = $row.StringData(2) }
    }
    finally { [void]$view.Close() }
    $properties.Template = $summary.Property(7)
    $properties.Producer = $summary.Property(18)
    $properties
}

function Write-WinGetManifest($Release, $Installer, [string] $OutputRoot) {
    $version = $Release.Version
    if ($Installer.ProductName -cne 'TypeThat' -or $Installer.Manufacturer -cne 'Lior Kamrat' -or
        $Installer.ProductVersion -cne $version -or $Installer.Template -cnotlike 'x64;*' -or
        $Installer.Producer -cnotlike 'WiX Toolset *' -or $Installer.ALLUSERS -or
        $Installer.UpgradeCode -cne '{AD2B5370-1FE7-4645-B7A3-7C381E2AE751}' -or
        $Installer.ProductCode -cnotmatch '^\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}\z') {
        throw 'Expected the matching TypeThat per-user x64 WiX installer.'
    }

    $folder = New-Item -ItemType Directory -Path "$OutputRoot\manifests\l\LiorKamrat\TypeThat\$version" -ErrorAction Stop
    $base = "$folder\LiorKamrat.TypeThat"
    $header = "PackageIdentifier: LiorKamrat.TypeThat`nPackageVersion: $version"
    @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.1.28.0.schema.json

$header
DefaultLocale: en-US
ManifestType: version
ManifestVersion: 1.28.0
"@ | Set-Content -LiteralPath "$base.yaml" -Encoding utf8NoBOM

    @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.1.28.0.schema.json

$header
PackageLocale: en-US
Publisher: Lior Kamrat
PublisherUrl: https://github.com/likamrat
PublisherSupportUrl: https://github.com/likamrat/TypeThat/issues
PackageName: TypeThat
PackageUrl: https://github.com/likamrat/TypeThat
License: MIT
LicenseUrl: https://github.com/likamrat/TypeThat/blob/v$version/LICENSE
ShortDescription: Type saved text into the field you choose, one character at a time.
Description: Press a shortcut to start typing saved text. Switching fields pauses typing. Press Esc to stop.
ReleaseNotesUrl: https://github.com/likamrat/TypeThat/releases/tag/v$version
ManifestType: defaultLocale
ManifestVersion: 1.28.0
"@ | Set-Content -LiteralPath "$base.locale.en-US.yaml" -Encoding utf8NoBOM

    @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.1.28.0.schema.json

$header
MinimumOSVersion: 10.0.22000.0
InstallerType: wix
Scope: user
UpgradeBehavior: install
UnsupportedArguments:
- location
Installers:
- Architecture: x64
  InstallerUrl: $($Release.Url)/$($Release.Msi)
  InstallerSha256: $($Release.Hashes[$Release.Msi])
  ProductCode: '$($Installer.ProductCode)'
  AppsAndFeaturesEntries:
  - UpgradeCode: '$($Installer.UpgradeCode)'
ManifestType: installer
ManifestVersion: 1.28.0
"@ | Set-Content -LiteralPath "$base.installer.yaml" -Encoding utf8NoBOM
    $folder.FullName
}

function Assert-WinGetChecksums($Release, [string[]] $Sidecar, [string[]] $Sums) {
    $expected = "$($Release.Hashes[$Release.Msi])  $($Release.Msi)"
    $entries = @($Sums | Where-Object { $_ -match '\.msi$' })
    if ($Sidecar.Count -ne 1 -or $Sidecar[0] -cne $expected -or $entries.Count -ne 1 -or $entries[0] -cne $expected) {
        throw 'The MSI must match both release checksum files.'
    }
}

function Get-ReleaseProjectVersion([string] $Commit) {
    # The original v1.0.0 commit keeps the app under standalone. Later commits keep it under src.
    $path = git ls-tree --full-tree --name-only $Commit src/TypeThat.App/TypeThat.App.csproj standalone/TypeThat.App/TypeThat.App.csproj
    if ($LASTEXITCODE -or @($path).Count -ne 1) { throw 'Expected one TypeThat app project in the release.' }
    $project = git show "${Commit}:$path"
    if ($LASTEXITCODE) { throw 'Could not read the tagged project.' }
    ([xml]($project -join "`n")).Project.PropertyGroup.Version
}

function New-WinGetManifest($Release, [string] $ReleaseDirectory, [string] $OutputRoot) {
    git merge-base --is-ancestor $Release.Commit HEAD
    if ($LASTEXITCODE) { throw 'The release commit must be in the checked-out main history.' }
    if ((Get-ReleaseProjectVersion $Release.Commit) -cne $Release.Version) {
        throw 'The tagged project version does not match the release.'
    }
    foreach ($name in $Release.Hashes.Keys) {
        $hash = Get-FileHash -LiteralPath "$ReleaseDirectory\$name" -Algorithm SHA256 -ErrorAction Stop
        if ($hash.Hash -cne $Release.Hashes[$name]) { throw "Release digest mismatch: $name" }
    }
    $msi = Join-Path $ReleaseDirectory $Release.Msi
    Assert-WinGetChecksums $Release (Get-Content -LiteralPath "$msi.sha256") (Get-Content -LiteralPath "$ReleaseDirectory\SHA256SUMS")
    Assert-ReleaseSignature (Get-AuthenticodeSignature -LiteralPath $msi -ErrorAction Stop)
    Write-WinGetManifest $Release (Read-WinGetInstaller (Resolve-Path -LiteralPath $msi).Path) $OutputRoot
}

function Get-WinGetAuthenticationWarning([string] $Token) {
    if ([string]::IsNullOrWhiteSpace($Token)) {
        return 'WINGET_TOKEN is missing. Add it to the winget environment before publishing.'
    }

    $unavailable = 'Could not verify WinGet access. Check GitHub availability and rate limits before publishing.'
    foreach ($path in 'user', 'repos/microsoft/winget-pkgs') {
        try {
            $response = Invoke-WebRequest -Method GET -Uri "https://api.github.com/$path" `
                -Headers @{ Authorization = "Bearer $Token" } -SkipHttpErrorCheck -MaximumRedirection 0 `
                -TimeoutSec 15 -ErrorAction Stop
        }
        catch {
            # Request errors can include sensitive response details.
            return $unavailable
        }
        if ($response.StatusCode -eq 401) {
            return 'GitHub rejected WINGET_TOKEN. Replace the invalid or expired token in the winget environment.'
        }
        if ($response.Headers['X-GitHub-SSO'] -match '^required\b') {
            return 'Authorize WINGET_TOKEN for Microsoft SSO before publishing.'
        }
        if ($response.StatusCode -in 403, 404) {
            return 'Could not verify GitHub access. Check rate limits, repository access and Microsoft SSO for WINGET_TOKEN.'
        }
        if ($response.StatusCode -ne 200) {
            return $unavailable
        }
        if ($path -eq 'user') {
            $scopes = $response.Headers['X-OAuth-Scopes']
            if ($null -eq $scopes) {
                return 'Could not verify token scopes. Check that WINGET_TOKEN is a classic token with public_repo.'
            }
            if (($scopes -join ',') -notmatch '(^|,)\s*(public_repo|repo)\s*(,|$)') {
                return 'WINGET_TOKEN lacks public_repo. Update the token in the winget environment.'
            }
            $expiry = $response.Headers['GitHub-Authentication-Token-Expiration'] -join ''
        }
    }

    if (!$expiry) { return }
    $expires = [DateTimeOffset]::MinValue
    if (![DateTimeOffset]::TryParse($expiry.Replace(' UTC', 'Z'), [ref]$expires)) {
        return 'Could not verify the expiration of WINGET_TOKEN. Check the token settings before publishing.'
    }
    if ($expires -le [DateTimeOffset]::UtcNow.AddDays(7)) {
        return 'WINGET_TOKEN expires within seven days. Renew it, update the winget environment and reauthorize Microsoft SSO.'
    }
}

function Assert-WinGetSubmissionAvailable([string] $Tag) {
    $version = Get-WinGetVersion $Tag
    $api = 'https://api.github.com'
    $path = "manifests/l/LiorKamrat/TypeThat/$version"
    $existing = Invoke-WebRequest "$api/repos/microsoft/winget-pkgs/contents/$path" -SkipHttpErrorCheck
    if ($existing.StatusCode -eq 200) { throw "WinGet already contains LiorKamrat.TypeThat $version." }
    if ($existing.StatusCode -ne 404) { throw "Could not check the WinGet version (HTTP $($existing.StatusCode))." }
    $query = [uri]::EscapeDataString('repo:microsoft/winget-pkgs is:pr is:open "TypeThat" in:title,body')
    $search = Invoke-RestMethod "$api/search/issues?q=$query"
    if ($search.incomplete_results -ne $false -or $search.total_count -ne 0) {
        throw 'Check open TypeThat pull requests in microsoft/winget-pkgs before submitting.'
    }
}
