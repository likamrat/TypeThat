#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:GITHUB_REPOSITORY -ne 'likamrat/TypeThat' -or
    $env:GITHUB_JOB -ne 'validate' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
    $env:RUNNER_OS -ne 'Windows' -or $env:RUNNER_ARCH -ne 'X64') {
    throw 'Run only in the WinGet validation job on a disposable GitHub-hosted Windows x64 runner.'
}

. "$PSScriptRoot\..\..\packaging\WinGet.ps1"
$version = Get-WinGetVersion $env:RELEASE_TAG
$release = "$env:RUNNER_TEMP\release"
$msi = Read-WinGetInstaller "$release\TypeThat-$version-win-x64.msi"
$product = $msi.ProductCode
$installer = New-Object -ComObject WindowsInstaller.Installer
# ProductsEx with an empty SID and all contexts includes this user and the machine.
$allContexts = 7
$userUnmanaged = 2
$folder = "$env:LOCALAPPDATA\Programs\TypeThat"
$winget = "$env:RUNNER_TEMP\cli\winget.exe"
$options = '--accept-source-agreements', '--disable-interactivity'

function Assert-TypeThatAbsent {
    if ($installer.ProductState($product) -ne -1 -or @($installer.RelatedProducts($msi.UpgradeCode)).Count -ne 0 -or
        @($installer.ProductsEx($product, '', $allContexts)).Count -ne 0 -or (Test-Path -LiteralPath $folder) -or
        (Test-Path -LiteralPath "$env:LOCALAPPDATA\TypeThat")) {
        throw 'Expected no TypeThat installation, related product or user data.'
    }
    # An unindexed MSI has an ARP name but not necessarily its community package ID.
    & $winget list --name TypeThat --exact @options
    if ($LASTEXITCODE -ne 0x8A150014) { throw "Expected no WinGet match for TypeThat, got $LASTEXITCODE." }
}

Assert-TypeThatAbsent
& $winget settings --enable LocalManifestFiles
if ($LASTEXITCODE) { throw "Could not enable local WinGet manifests on the hosted runner: $LASTEXITCODE." }

& $winget install --manifest $env:MANIFEST --scope user --architecture x64 --silent --no-upgrade --accept-package-agreements @options
if ($LASTEXITCODE) { throw "WinGet install failed: $LASTEXITCODE." }

$related = @($installer.RelatedProducts($msi.UpgradeCode))
$instances = @($installer.ProductsEx($product, '', $allContexts))
if ($related.Count -ne 1 -or $related[0] -ne $product -or $instances.Count -ne 1) {
    throw "Expected exactly one TypeThat installation matching $product."
}
$entry = $instances[0]
if ($entry.ProductCode() -ne $product -or $entry.Context() -ne $userUnmanaged -or $entry.State() -ne 5 -or
    $entry.InstallProperty('InstalledProductName') -cne 'TypeThat' -or $entry.InstallProperty('Publisher') -cne 'Lior Kamrat' -or
    $entry.InstallProperty('VersionString') -cne $version -or $entry.InstallProperty('InstallLocation').TrimEnd('\') -ne $folder) {
    throw "Expected only the per-user TypeThat $version product $product in $folder."
}
$exe = Get-Item -LiteralPath "$folder\TypeThat.exe"
$hash = (Get-FileHash -LiteralPath $exe.FullName -Algorithm SHA256).Hash
if ($exe.VersionInfo.ProductVersion.Split('+')[0] -cne $version -or
    (Get-Content -LiteralPath "$release\SHA256SUMS") -cnotcontains "$hash  TypeThat.exe") {
    throw "Installed TypeThat.exe does not match the signed $version release."
}
# A per-user MSI can have its ARP entry in HKLM. Use the MSI context above, not WinGet's hive filter.
& $winget list --name TypeThat --exact @options
if ($LASTEXITCODE) { throw "WinGet did not detect the installed TypeThat: $LASTEXITCODE." }

& $winget uninstall --product-code $product --silent @options
if ($LASTEXITCODE) { throw "WinGet uninstall failed: $LASTEXITCODE." }
Assert-TypeThatAbsent
# The final successful absence check returns APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND.
exit 0
