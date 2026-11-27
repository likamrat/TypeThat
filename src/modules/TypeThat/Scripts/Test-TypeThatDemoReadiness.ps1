# Copyright (c) Microsoft Corporation
# The Microsoft Corporation licenses this file to you under the MIT license.
# See the LICENSE file in the project root for more information.

#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class TypeThatDemoDesktop
{
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
}
'@
$winapp = Get-Command winapp -ErrorAction SilentlyContinue
$powerToys = Get-CimInstance Win32_Process -Filter "Name='PowerToys.exe'"
$os = Get-CimInstance Win32_OperatingSystem
[pscustomobject]@{
    Architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
    WindowsVersion = $os.Version
    WindowsBuild = $os.BuildNumber
    PowerShellVersion = $PSVersionTable.PSVersion.ToString()
    SessionId = [Diagnostics.Process]::GetCurrentProcess().SessionId
    UserInteractive = [Environment]::UserInteractive
    ForegroundWindowAvailable = [TypeThatDemoDesktop]::GetForegroundWindow() -ne [IntPtr]::Zero
    UiAutomationCliAvailable = $null -ne $winapp
    InstalledPowerToysRunning = @($powerToys).Count -gt 0
    DebugUniversalCRuntimePresent = Test-Path -LiteralPath (Join-Path $env:WINDIR 'System32\ucrtbased.dll')
    ProbeOnly = $true
} | ConvertTo-Json
