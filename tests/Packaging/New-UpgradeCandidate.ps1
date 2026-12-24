#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

<#
.SYNOPSIS
Builds an unsigned upgrade rehearsal from HEAD without installing either package.
.DESCRIPTION
Use the signed v1.0.0 MSI and both checksum files in one directory. Only the
temporary source archive gets a higher patch number when versions are equal.
Keep the returned SHA-256 separately from upgrade.json and the unsigned MSI.
The manifest names files relative to the baseline and candidate directories.
.EXAMPLE
.\New-UpgradeCandidate.ps1 -BaselineDirectory .\baseline -OutputDirectory .\unsigned
#>
param(
    [Parameter(Mandatory)] [string] $BaselineDirectory,
    [Parameter(Mandatory)] [string] $OutputDirectory,
    [string] $Wix = 'wix.exe',
    [ValidateSet('x64', 'arm64')] [string] $Architecture = 'x64'
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\UpgradeChecks.ps1"
$baseline = (Get-Item -LiteralPath $BaselineDirectory).FullName
$previous = Join-Path $baseline 'TypeThat-1.0.0-win-x64.msi'
$previousExeHash = Assert-UpgradeBaseline $previous
$root = (Get-Item -LiteralPath "$PSScriptRoot\..\..").FullName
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
    $project = "$stage\source\src\TypeThat.App\TypeThat.App.csproj"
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
    & "$stage\source\packaging\Build-Installer.ps1" -Architecture $Architecture -TestSetup -Wix $Wix | Out-Host
    $msi = "$stage\source\artifacts\installer\TypeThat-$version-win-$Architecture.msi"
    & $Wix msi decompile $msi -o "$stage\package.wxs" -x "$stage\payload" | Out-Host
    if ($LASTEXITCODE) { throw 'Could not extract the candidate payload.' }
    $exeHash = (Get-FileHash -LiteralPath "$stage\payload\File\TypeThatExe").Hash
    $hash = (Get-FileHash -LiteralPath $msi).Hash
    $output = New-Item -ItemType Directory -Path $OutputDirectory
    $copy = Copy-Item -LiteralPath $msi -Destination $output.FullName -PassThru
    # Installer COM readers can keep their database open until PowerShell exits.
    # Inspect the staged copy, never the scratch file we need to remove.
    $pair = & "$PSScriptRoot\Test-Installer.ps1" -PreviousMsi $previous -Msi $copy.FullName
    if ($pair.Sha256 -cne $hash) { throw 'Candidate copy mismatch.' }
    Assert-UpgradePair $pair $version
    foreach ($path in $previous, $copy.FullName) {
        $package = Read-WinGetInstaller $path
        $template = if ($path -eq $previous) { 'x64;*' } else { "$Architecture;*" }
        if ($package.Template -notlike $template -or $package.ALLUSERS -or $package.Manufacturer -cne 'Lior Kamrat' -or
            $package.ProductName -cne 'TypeThat' -or $package.Producer -cnotlike 'WiX Toolset *') {
            throw 'Expected only per-user TypeThat installers for the chosen architecture.'
        }
    }
    $pair | Add-Member -NotePropertyMembers @{
        Revision = $revision
        SourceVersion = $source
        PreviousMsi = Split-Path -Leaf $previous
        PreviousExeSha256 = $previousExeHash
        Msi = $copy.Name
        ExeSha256 = $exeHash
    }
    $pair | ConvertTo-Json | Set-Content -LiteralPath "$output\upgrade.json"
    Write-Host "Baseline MSI $($pair.PreviousSha256); unsigned candidate MSI $($pair.Sha256)"
}
finally {
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}
(Get-FileHash -LiteralPath "$output\upgrade.json").Hash
