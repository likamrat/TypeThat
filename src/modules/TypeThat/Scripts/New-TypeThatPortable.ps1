# Copyright (c) Microsoft Corporation
# The Microsoft Corporation licenses this file to you under the MIT license.
# See the LICENSE file in the project root for more information.

#requires -Version 7.0
param(
    [Parameter(Mandatory)]
    [string]$DestinationDirectory,
    [ValidateSet('x64','ARM64')]
    [string]$Platform = 'x64'
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\..'))
$runtime = Join-Path $root "$Platform\Release\WinUI3Apps"
foreach ($file in @('PowerToys.TypeThat.exe','PowerToys.TypeThat.dll','PowerToys.TypeThat.pri','PowerToys.TypeThat.runtimeconfig.json')) {
    if (!(Test-Path -LiteralPath (Join-Path $runtime $file) -PathType Leaf)) {
        throw "Build the complete Release TypeThat.UI project first. Missing: $file"
    }
}
if (Test-Path -LiteralPath (Join-Path $runtime 'TypeThat.LocalData')) {
    throw 'The build directory contains a local library. Refusing to package it.'
}
$destination = [IO.Path]::GetFullPath($DestinationDirectory)
$archive = $destination + '.zip'
if (Test-Path -LiteralPath $destination) {
    throw "Choose a new package destination to avoid overwriting data: $destination"
}
if (Test-Path -LiteralPath $archive) {
    throw "Archive already exists: $archive"
}
if ($destination.StartsWith($runtime + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
    throw 'The package destination must not be inside the runtime being copied.'
}
New-Item -ItemType Directory -Path $destination | Out-Null
Copy-Item -LiteralPath $runtime -Destination (Join-Path $destination 'runtime') -Recurse
foreach ($file in @('Start-TypeThatDemo.ps1','Test-TypeThatDemoReadiness.ps1','Test-TypeThatShortcutCapture.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $destination
}
foreach ($file in @('LICENSE','NOTICE.md')) {
    if (Test-Path -LiteralPath (Join-Path $root $file)) {
        Copy-Item -LiteralPath (Join-Path $root $file) -Destination $destination
    }
}
$manifest = [Collections.Generic.List[object]]::new()
foreach ($file in Get-ChildItem -LiteralPath $destination -File -Recurse) {
    $manifest.Add([pscustomobject]@{
        Path = [IO.Path]::GetRelativePath($destination,$file.FullName)
        Length = $file.Length
        Sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    })
}
[pscustomobject]@{
    Application = 'TypeThat'
    Configuration = 'Release'
    Platform = $Platform
    LocalUncommittedBuild = $true
    Scope = 'Standalone native app testing; not a full PowerToys installer or integration sign-off'
    CreatedUtc = [DateTimeOffset]::UtcNow.ToString('O')
    Files = $manifest
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $destination 'manifest.json')
[IO.Compression.ZipFile]::CreateFromDirectory($destination,$archive,[IO.Compression.CompressionLevel]::Optimal,$false)
[pscustomobject]@{
    PackageDirectory = $destination
    Archive = $archive
    Sha256 = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
}
