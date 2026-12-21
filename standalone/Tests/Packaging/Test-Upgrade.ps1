#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

param(
    [Parameter(Mandatory)] $Pair,
    [Parameter(Mandatory)] [ValidateSet('enabled', 'disabled')] [string] $Startup
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\UpgradeChecks.ps1"
Assert-UpgradeRunner
Assert-UpgradePair $Pair (Get-UpgradeVersion $Pair.SourceVersion '1.0.0')
if ($Pair.Revision -cne $env:GITHUB_SHA -or (Assert-UpgradeBaseline $Pair.PreviousMsi) -cne $Pair.PreviousExeSha256) {
    throw 'The prepared upgrade does not match this revision and release.'
}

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

function Install-PackageFile([string] $Path, [string] $Hash, [string] $Log, [string] $Options) {
    if ((Get-FileHash -LiteralPath $Path).Hash -cne $Hash) { throw 'The prepared MSI changed.' }
    $arguments = "/i `"$Path`" /qn /norestart /L*v `"$Log`" $Options"
    $client = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $arguments -PassThru -Wait
    if ($client.ExitCode -ne 0) { throw "Windows Installer returned $($client.ExitCode) for $Path." }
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

Install-PackageFile $Pair.PreviousMsi $Pair.PreviousSha256 "$env:RUNNER_TEMP\baseline.log" "INSTALLFOLDER=`"$folder`""
Assert-Installed $Pair.PreviousProductCode $Pair.PreviousVersion $Pair.PreviousExeSha256
Assert-Startup
dotnet run --file "$PSScriptRoot\UpgradeData.cs" -c Release -- seed $data
if ($LASTEXITCODE) { throw 'Could not seed the released user data.' }
$files = Get-ChildItem -LiteralPath $data -Recurse -File | Get-FileHash
$command = if ($Startup -eq 'enabled') {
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
Assert-Startup $command
foreach ($file in $files) {
    if ((Get-FileHash -LiteralPath $file.Path).Hash -cne $file.Hash) { throw "Changed sample data: $($file.Path)" }
}
dotnet run --file "$PSScriptRoot\UpgradeData.cs" -c Release --no-build -- check $data
if ($LASTEXITCODE) { throw 'The upgraded data is not readable.' }
Write-Host "Verified folder, library, backup, settings, picker, shortcuts and startup ($Startup)."
