# Copyright (c) Microsoft Corporation
# The Microsoft Corporation licenses this file to you under the MIT license.
# See the LICENSE file in the project root for more information.

#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$runtime = Join-Path $PSScriptRoot 'runtime'
$executable = Join-Path $runtime 'PowerToys.TypeThat.exe'
if (!(Test-Path -LiteralPath $executable -PathType Leaf)) {
    throw 'Extract the complete portable package before launching TypeThat.'
}
if (Get-CimInstance Win32_Process -Filter "Name='PowerToys.TypeThat.exe'") {
    throw 'TypeThat is already running. A second instance will not be activated.'
}
$data = Join-Path $PSScriptRoot 'data'
$process = Start-Process -FilePath $executable -ArgumentList @('--minimized','--data-directory',('"' + $data + '"')) -WindowStyle Minimized -WorkingDirectory $runtime -PassThru
Start-Sleep -Seconds 2
$process.Refresh()
if ($process.HasExited) {
    throw "TypeThat exited with code $($process.ExitCode)."
}
[pscustomobject]@{
    ProcessId = $process.Id
    DataDirectory = $data
    RequestedWindowState = 'Minimized, without activation'
    InstalledPowerToysModified = $false
}
