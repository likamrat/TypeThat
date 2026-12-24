#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

. "$PSScriptRoot\ReleaseSigning.ps1"

# v1.0.0 gets its ARM64 installer after publication. Add its signed SHA-256 here once it is approved.
# Its source is later than the v1.0.0 tag, but the app source is the same.
$firstArm64Installer = ''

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

    # x64 is required. ARM64 is included when the release has it.
    $msi = @("TypeThat-$version-win-x64.msi", "TypeThat-$version-win-arm64.msi" |
        Where-Object { $_ -like '*-x64.msi' -or $Release.assets.name -ccontains $_ })
    $url = "https://github.com/likamrat/TypeThat/releases/download/$Tag"
    $hashes = [ordered]@{}
    foreach ($name in @($msi | ForEach-Object { $_, "$_.sha256" }) + 'SHA256SUMS') {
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
        'ff2515e901dfd0fc2a06767800f14bda2e1c7e70' = '2CFBD7F035C0166D321CAA11943BAA593C9514D47FA4EE7DAF4020AEC0725AD3'
        'd899154cc471bf55e0f45e03bad595c512535a91' = '5A3DAD56ABAEF2EFE88F5E3A51297BC1C91D5696B6EB89E2B757297902A35E53'
    }
    if ($Tag -ceq 'v1.0.0' -and ($hashes[$msi[0]] -cne $known[$Commit] -or
        ($msi[1] -and ($Commit -cne 'd899154cc471bf55e0f45e03bad595c512535a91' -or $hashes[$msi[1]] -cne $firstArm64Installer)))) {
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

# Pass the installers in the same order as $Release.Msi.
function Write-WinGetManifest($Release, [object[]] $Installers, [string] $OutputRoot) {
    $version = $Release.Version
    $entries = foreach ($index in 0..(@($Release.Msi).Count - 1)) {
        $msi = @($Release.Msi)[$index]
        $installer = $Installers[$index]
        $architecture = $msi -creplace '^.*-win-(x64|arm64)\.msi$', '$1'
        if ($installer.ProductName -cne 'TypeThat' -or $installer.Manufacturer -cne 'Lior Kamrat' -or
            $installer.ProductVersion -cne $version -or $installer.Template -notlike "$architecture;*" -or
            $installer.Producer -cnotlike 'WiX Toolset *' -or $installer.ALLUSERS -or
            $installer.UpgradeCode -cne '{AD2B5370-1FE7-4645-B7A3-7C381E2AE751}' -or
            $installer.ProductCode -cnotmatch '^\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}\z') {
            throw "Expected the matching TypeThat per-user $architecture WiX installer."
        }
        @"
- Architecture: $architecture
  InstallerUrl: $($Release.Url)/$msi
  InstallerSha256: $($Release.Hashes[$msi])
  ProductCode: '$($installer.ProductCode)'
  AppsAndFeaturesEntries:
  - UpgradeCode: '$($installer.UpgradeCode)'
"@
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
$($entries -join [Environment]::NewLine)
ManifestType: installer
ManifestVersion: 1.28.0
"@ | Set-Content -LiteralPath "$base.installer.yaml" -Encoding utf8NoBOM
    $folder.FullName
}

function Assert-WinGetChecksums($Release, [string[]] $Sidecar, [string[]] $Sums) {
    $expected = @($Release.Msi | ForEach-Object { "$($Release.Hashes[$_])  $_" }) -join "`n"
    if (($Sidecar -join "`n") -cne $expected -or (@($Sums | Where-Object { $_ -match '\.msi$' }) -join "`n") -cne $expected) {
        throw 'Every MSI must match both release checksum files.'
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
    $msi = @($Release.Msi | ForEach-Object { (Resolve-Path -LiteralPath (Join-Path $ReleaseDirectory $_)).Path })
    Assert-WinGetChecksums $Release @($msi | ForEach-Object { Get-Content -LiteralPath "$_.sha256" }) (Get-Content -LiteralPath "$ReleaseDirectory\SHA256SUMS")
    $msi | ForEach-Object { Assert-ReleaseSignature (Get-AuthenticodeSignature -LiteralPath $_ -ErrorAction Stop) }
    Write-WinGetManifest $Release @($msi | ForEach-Object { Read-WinGetInstaller $_ }) $OutputRoot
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

function Submit-WinGetManifest([string] $WingetCreate, [string] $ManifestFolder) {
    if ([string]::IsNullOrWhiteSpace($env:WINGET_CREATE_GITHUB_TOKEN)) {
        throw "Publishing isn't set up. The maintainer needs to check the publishing settings."
    }

    # Workflow logs are public, and this tool's errors can describe the account and its access. Never print its output.
    $ErrorActionPreference = 'Continue'
    $PSNativeCommandUseErrorActionPreference = $false
    $output = & $WingetCreate submit --no-open $ManifestFolder 2>&1
    $failed = $LASTEXITCODE
    $pullRequest = [regex]::Match($output -join "`n", 'https://github\.com/microsoft/winget-pkgs/pull/[0-9]+').Value
    if ($failed -or !$pullRequest) {
        throw "Publishing didn't finish. Look for a pull request in microsoft/winget-pkgs before retrying. The maintainer needs to check the publishing settings."
    }
    "Opened $pullRequest"
}
