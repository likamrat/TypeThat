#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

# Build from a clean archive of HEAD. This step never installs either package.
param(
    [Parameter(Mandatory)] [string] $BaselineDirectory,
    [Parameter(Mandatory)] [string] $OutputDirectory,
    [string] $Wix = 'wix.exe'
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\UpgradeChecks.ps1"
$baseline = (Get-Item -LiteralPath $BaselineDirectory).FullName
$previous = Join-Path $baseline 'TypeThat-1.0.0-win-x64.msi'
$previousExeHash = Assert-UpgradeBaseline $previous
$root = (Get-Item -LiteralPath "$PSScriptRoot\..\..\..").FullName
$revision = git -C $root rev-parse HEAD
if ($LASTEXITCODE -or ($env:GITHUB_ACTIONS -eq 'true' -and $revision -cne $env:GITHUB_SHA)) {
    throw 'Cannot verify the candidate revision.'
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a new directory for the unsigned upgrade candidate.' }
$stage = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))
try {
    git -C $root archive --format=zip "--output=$stage\source.zip" $revision
    if ($LASTEXITCODE) { throw 'Could not archive the candidate.' }
    [IO.Compression.ZipFile]::ExtractToDirectory("$stage\source.zip", "$stage\source")
    $project = "$stage\source\standalone\TypeThat.App\TypeThat.App.csproj"
    $xml = [xml](Get-Content -LiteralPath $project -Raw)
    $node = $xml.SelectNodes('/Project/PropertyGroup/Version')
    if ($node.Count -ne 1) { throw 'Expected one TypeThat project version.' }
    $source = $node[0].InnerText
    $version = Get-UpgradeVersion $source '1.0.0'
    if ($version -cne $source) {
        $node[0].InnerText = $version
        $xml.Save($project)
    }
    Write-Host "Upgrade rehearsal only: $revision, source $source, testing 1.0.0 -> $version"
    & "$stage\source\standalone\Packaging\Build-Installer.ps1" -TestSetup -Wix $Wix | Out-Host
    $msi = "$stage\source\artifacts\installer\TypeThat-$version-win-x64.msi"
    $pair = & "$PSScriptRoot\Test-Installer.ps1" -PreviousMsi $previous -Msi $msi
    Assert-UpgradePair $pair $version
    foreach ($path in $previous, $msi) {
        $package = Read-WinGetInstaller $path
        if ($package.Template -cnotlike 'x64;*' -or $package.ALLUSERS -or $package.Manufacturer -cne 'Lior Kamrat') {
            throw 'Expected only per-user x64 TypeThat installers.'
        }
    }
    & $Wix msi decompile $msi -o "$stage\package.wxs" -x "$stage\payload" | Out-Host
    if ($LASTEXITCODE) { throw 'Could not extract the candidate payload.' }
    $exeHash = (Get-FileHash -LiteralPath "$stage\payload\File\TypeThatExe").Hash
    $output = New-Item -ItemType Directory -Path $OutputDirectory
    $copy = Copy-Item -LiteralPath $msi -Destination $output.FullName -PassThru
    if ((Get-FileHash -LiteralPath $copy.FullName).Hash -cne $pair.Sha256) { throw 'Candidate copy mismatch.' }
    $pair | Add-Member -NotePropertyMembers @{
        Revision = $revision
        SourceVersion = $source
        PreviousMsi = $previous
        PreviousExeSha256 = $previousExeHash
        Msi = $copy.FullName
        ExeSha256 = $exeHash
    }
    $pair | ConvertTo-Json | Set-Content -LiteralPath "$output\upgrade.json"
    Write-Host "Baseline MSI $($pair.PreviousSha256); unsigned candidate MSI $($pair.Sha256)"
    $pair
}
finally {
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}
