#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

<#
.SYNOPSIS
Runs only in the TypeThat Upgrade workflow, once per disposable Windows runner.
.DESCRIPTION
For local checks run Test-UpgradeChecks.ps1 and New-UpgradeCandidate.ps1 instead.
This silent transaction checks startup registration and shortcut targets, not
sign-in, launch, keyboard input, the visible wizard or a signed final release.
There is no local override. A local guest would need a trusted host to create a
fresh instance per case, bind read-only inputs and execution to that instance,
collect its result and dispose of it. Guest account names cannot prove isolation.
#>
param(
    [Parameter(Mandatory)] [string] $ManifestSha256,
    [Parameter(Mandatory)] [ValidateSet('present', 'absent')] [string] $Startup,
    [Parameter(Mandatory)] [ValidateSet('x64', 'arm64')] [string] $Architecture
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\UpgradeChecks.ps1"
Assert-UpgradeRunner $Architecture
$Pair = Read-UpgradePair "$env:RUNNER_TEMP\baseline" "$env:RUNNER_TEMP\unsigned" $ManifestSha256 $env:GITHUB_SHA $Architecture

$installer = New-Object -ComObject WindowsInstaller.Installer
$folder = "$env:LOCALAPPDATA\Upgrade sample\TypeThat"
$default = "$env:LOCALAPPDATA\Programs\TypeThat"
$data = "$env:LOCALAPPDATA\TypeThat"
$programs = [Environment]::GetFolderPath('Programs')
$link = Join-Path $programs 'TypeThat.lnk'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$approved = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
$allContexts = 7

function Assert-Startup([string] $Expected) {
    $runEntry = if (Test-Path -LiteralPath $run) { Get-ItemProperty -LiteralPath $run }
    $approvedEntry = if (Test-Path -LiteralPath $approved) { Get-ItemProperty -LiteralPath $approved }
    Assert-StartupValue $runEntry $approvedEntry $Expected
}

# Prints why an install failed and what it left. It must never change the result.
function Show-InstallFailure([string] $Log) {
    try {
        $lines = @(Get-Content -LiteralPath $Log)
        $next = 0
        foreach ($match in $lines | Select-String 'Return value 3\.|returned actual error code') {
            for ($i = [Math]::Max($next, $match.LineNumber - 21); $i -lt [Math]::Min($lines.Count, $match.LineNumber + 2); $i++) {
                if ($lines[$i] -notmatch 'CustomActionData') { Write-Host "$($i + 1) | $($lines[$i])" }
            }
            $next = [Math]::Max($next, $i)
        }
        foreach ($product in $Pair.PreviousProductCode, $Pair.ProductCode) {
            Write-Host "Product $product has state $($installer.ProductState($product)). 5 is installed, -1 is unknown."
        }
        foreach ($root in 'HKCU:\Software', 'HKLM:\Software', 'HKLM:\Software\WOW6432Node') {
            Get-ItemProperty "$root\Microsoft\Windows\CurrentVersion\Uninstall\*" -ErrorAction Ignore |
                Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq 'TypeThat' } |
                ForEach-Object { Write-Host "Installed apps: $($_.PSChildName), $($_.DisplayVersion), $($_.InstallLocation)" }
        }
        Write-Host "Files in ${folder}: $(@(Get-ChildItem -LiteralPath $folder -Recurse -File -Force -ErrorAction Ignore).Count)"
    }
    catch { Write-Host "Could not describe the failed install: $_" }
}

function Install-PackageFile([string] $Path, [string] $Hash, [string] $Log, [string] $Options) {
    if ((Get-FileHash -LiteralPath $Path).Hash -cne $Hash) { throw 'The prepared MSI changed.' }
    $arguments = "/i `"$Path`" /qn /norestart /L*v `"$Log`" $Options"
    $client = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $arguments -PassThru -Wait
    if ($client.ExitCode -ne 0) {
        Show-InstallFailure $Log
        throw "Windows Installer returned $($client.ExitCode) for $Path."
    }
}

function Assert-Installed([string] $Product, [string] $Version, [string] $ExeHash) {
    $related = @($installer.RelatedProducts($Pair.UpgradeCode))
    $entries = @($installer.ProductsEx($Product, '', $allContexts))
    if ($related.Count -ne 1 -or $related[0] -ne $Product -or $entries.Count -ne 1) {
        throw "Expected exactly one related product: $Product."
    }
    $entry = $entries[0]
    if ($entry.Context() -ne 2 -or $entry.State() -ne 5 -or $entry.ProductCode() -ne $Product -or
        $entry.InstallProperty('InstalledProductName') -cne 'TypeThat' -or
        $entry.InstallProperty('Publisher') -cne 'Lior Kamrat' -or $entry.InstallProperty('VersionString') -cne $Version -or
        $entry.InstallProperty('InstallLocation').TrimEnd('\') -ne $folder -or (Test-Path -LiteralPath $default)) {
        throw "Expected per-user TypeThat $Version only in $folder."
    }
    $exe = Get-Item -LiteralPath "$folder\TypeThat.exe"
    if ($exe.VersionInfo.ProductVersion.Split('+')[0] -cne $Version -or
        (Get-FileHash -LiteralPath $exe.FullName).Hash -cne $ExeHash) { throw 'Incorrect installed executable.' }
    $links = @(Get-ChildItem -LiteralPath $programs -File -Filter 'TypeThat*.lnk')
    if ($links.Count -ne 1 -or $links[0].FullName -ne $link) { throw 'Expected one TypeThat Start menu shortcut.' }
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
    if ($shortcut.TargetPath -ne $exe.FullName -or $shortcut.WorkingDirectory.TrimEnd('\') -ne $folder -or $shortcut.Arguments) {
        throw 'The Start menu shortcut does not open the installed copy.'
    }
    Write-Host "Verified per-user $Product, $Version, TypeThat.exe $ExeHash in the chosen folder."
}

if (@($installer.RelatedProducts($Pair.UpgradeCode)).Count -or
    @($installer.ProductsEx($Pair.PreviousProductCode, '', $allContexts)).Count -or
    @($installer.ProductsEx($Pair.ProductCode, '', $allContexts)).Count -or
    (Get-Process | Where-Object ProcessName -eq TypeThat)) { throw 'Expected no TypeThat products or running app.' }
foreach ($path in $folder, $default, $data, $link, 'HKCU:\Software\TypeThat\Installer') {
    if (Test-Path -LiteralPath $path) { throw "Expected a clean runner; found $path." }
}
Assert-Startup

foreach ($policy in 'HKCU:\Software\Policies\Microsoft\Windows\Installer', 'HKLM:\Software\Policies\Microsoft\Windows\Installer') {
    if ((Test-Path -LiteralPath $policy) -and (Get-ItemProperty -LiteralPath $policy).DisableRollback) {
        throw 'Windows Installer rollback must be enabled.'
    }
}
$sample = "$env:RUNNER_TEMP\sample"
dotnet run --file "$PSScriptRoot\UpgradeData.cs" -c Release -- seed $sample
if ($LASTEXITCODE) { throw 'Could not prepare the released user data.' }
dotnet run --file "$PSScriptRoot\UpgradeData.cs" -c Release --no-build -- check $sample
if ($LASTEXITCODE) { throw 'The sample data check is unavailable.' }

Install-PackageFile $Pair.PreviousMsi $Pair.PreviousSha256 "$env:RUNNER_TEMP\baseline.log" "INSTALLFOLDER=`"$folder`""
Assert-Installed $Pair.PreviousProductCode $Pair.PreviousVersion $Pair.PreviousExeSha256
Assert-Startup
if (Test-Path -LiteralPath $data) { throw 'Setup unexpectedly created user data.' }
Copy-Item -LiteralPath $sample -Destination $data -Recurse
$files = Get-ChildItem -LiteralPath $sample -Recurse -File | Get-FileHash
$command = if ($Startup -eq 'present') {
    if (!(Test-Path -LiteralPath $run)) { $null = New-Item -Path $run }
    $value = "`"$folder\TypeThat.exe`" --background"
    $null = New-ItemProperty -LiteralPath $run -Name TypeThat -PropertyType String -Value $value
    $value
}
Assert-Startup $command

# Do not uninstall or pass INSTALLFOLDER again. The upgrade must find the registered location.
$log = "$env:RUNNER_TEMP\upgrade.log"
Install-PackageFile $Pair.Msi $Pair.Sha256 $log
Assert-UpgradeLog (Get-Content -LiteralPath $log -Raw) $Pair.PreviousProductCode
if ($installer.ProductState($Pair.PreviousProductCode) -ne -1 -or
    @($installer.ProductsEx($Pair.PreviousProductCode, '', $allContexts)).Count) {
    throw 'The previous product is still registered.'
}
Assert-Installed $Pair.ProductCode $Pair.Version $Pair.ExeSha256
if (@(Get-ChildItem -LiteralPath $folder -Recurse -File -Force).Count -ne $Pair.FileCount) {
    throw 'The upgrade left files behind or did not install them all.'
}
Assert-Startup $command
foreach ($file in $files) {
    $path = Join-Path $data ([IO.Path]::GetRelativePath($sample, $file.Path))
    if ((Get-FileHash -LiteralPath $path).Hash -cne $file.Hash) { throw "Changed sample data: $path" }
}
dotnet run --file "$PSScriptRoot\UpgradeData.cs" -c Release --no-build -- check $data
if ($LASTEXITCODE) { throw 'The upgraded data is not readable.' }
Write-Host "Verified folder, library, backup, settings, picker, Start shortcut target and startup entry ($Startup)."
