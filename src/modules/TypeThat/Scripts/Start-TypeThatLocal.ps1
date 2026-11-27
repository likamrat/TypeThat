# Copyright (c) Microsoft Corporation
# The Microsoft Corporation licenses this file to you under the MIT license.
# See the LICENSE file in the project root for more information.

#requires -Version 7.0
param(
    [ValidateSet('x64','ARM64')]
    [string]$Platform = 'x64',
    [ValidateSet('Debug','Release')]
    [string]$Configuration = 'Debug',
    [string]$DataDirectory
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\..'))
$binaryDirectory = Join-Path $root "$Platform\$Configuration\WinUI3Apps"
$executable = Join-Path $binaryDirectory 'PowerToys.TypeThat.exe'
if (!(Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw "Build TypeThat.UI before launching: $executable"
}
if (!$DataDirectory) {
    $DataDirectory = Join-Path $binaryDirectory 'TypeThat.LocalData'
}
$resolvedData = [IO.Path]::GetFullPath($DataDirectory)
$running = Get-CimInstance Win32_Process -Filter "Name='PowerToys.TypeThat.exe'"
if ($running) {
    throw 'TypeThat is already running. A second launch could activate its editor; it was not started.'
}
$process = Start-Process -FilePath $executable -ArgumentList @('--minimized','--data-directory',('"' + $resolvedData + '"')) -WindowStyle Minimized -WorkingDirectory $binaryDirectory -PassThru
Start-Sleep -Seconds 2
$process.Refresh()
if ($process.HasExited) {
    throw "The local TypeThat process exited with code $($process.ExitCode)."
}
[pscustomobject]@{
    ProcessId = $process.Id
    Executable = $executable
    DataDirectory = $resolvedData
    RequestedWindowState = 'Minimized, without activation'
}
