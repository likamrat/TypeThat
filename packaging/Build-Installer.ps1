#Requires -Version 7.2
<#
.SYNOPSIS
Builds a Windows 11 x64 or ARM64 installer without running the app. Local builds are unsigned by default.
.DESCRIPTION
Use PowerShell 7.2+, the app's .NET SDK, Visual Studio C++ build tools for the chosen architecture
with the Windows SDK, and WiX CLI 5.0.2. Pass -Wix with the
full path to wix.exe if it isn't on PATH. The script publishes to a fresh folder
and writes artifacts\installer\TypeThat-<version>-win-<architecture>.msi. Interactive
setup offers to open TypeThat once on Finish. Setup never enables sign-in.

Save your edits before upgrading. Setup keeps the existing installation
folder, which defaults to %LOCALAPPDATA%\Programs\TypeThat. Windows Installer rolls back a
failed upgrade. To revert a completed upgrade, back up the library and uninstall
TypeThat. Leave Keep data selected before choosing Uninstall. If you choose
Delete data, setup permanently removes your saved texts, TypeThat settings
and logs only after it confirms that TypeThat was uninstalled.
Exported backups stay on your PC either way. Then install the previous compatible
MSI. Windows Installer rollback must be enabled.
.EXAMPLE
pwsh -NoProfile -File .\packaging\Build-Installer.ps1
.PARAMETER Architecture
x64 (the default) or arm64. Either can be built on an x64 PC.
.PARAMETER TestSetup
Check the real wizard controls, navigation and installer messages using the staged
objects and resources before linking the package. Does not show setup or install anything.
The ARM64 checks need an ARM64 PC.
.PARAMETER Sign
Sign and verify TypeThat binaries and the final MSI in the protected manual GitHub Actions release.
#>
param([string] $Wix = 'wix.exe', [ValidateSet('x64', 'arm64')] [string] $Architecture = 'x64', [switch] $TestSetup, [switch] $Sign)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ($TestSetup -and $Architecture -eq 'arm64' -and [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'Arm64') {
    throw 'Run the ARM64 setup checks on an ARM64 PC.'
}
if ($Sign) {
    . "$PSScriptRoot\ReleaseSigning.ps1"
    Assert-ReleaseEnvironment
}
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'src\TypeThat.App\TypeThat.App.csproj'
$output = Join-Path $root 'artifacts\installer'

if (!(Test-Path -LiteralPath $project -PathType Leaf)) { throw 'The TypeThat app project is missing.' }
if ((& $Wix --version) -notmatch '^5\.0\.2(\+|$)') { throw 'Use the WiX 5.0.2 command-line tool.' }

function Build-InstallerActions {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $components, $vcvars = if ($Architecture -eq 'arm64') { @('ARM64', 'x86.x64'), 'vcvarsamd64_arm64.bat' } else { 'x86.x64', 'vcvars64.bat' }
    $vs = & $vswhere -latest -products '*' -requires ($components -replace '^', 'Microsoft.VisualStudio.Component.VC.Tools.') -property installationPath
    if (!$vs) { throw "Visual Studio C++ $($components -join ' and ') build tools are required." }
    Copy-Item -LiteralPath "$PSScriptRoot\StartupCleanup.cpp", "$PSScriptRoot\Uninstall.cpp", "$PSScriptRoot\InstallFolder.cpp",
        "$PSScriptRoot\SetupChecks.h", "$PSScriptRoot\Setup.h", "$PSScriptRoot\Setup.cpp", "$PSScriptRoot\SetupWindow.cpp",
        "$PSScriptRoot\Setup.rc", "$publish\Assets\TypeThat.ico" -Destination $stage
    Push-Location $stage
    try {
        $cl = 'cl /nologo /std:c++17 /W4 /WX /O2 /MT /EHsc /LD'
        $libs = 'msi.lib user32.lib shell32.lib shlwapi.lib'
        $setup = "Setup.res InstallFolder.obj Uninstall.obj $libs comctl32.lib gdi32.lib ole32.lib uuid.lib dwmapi.lib"
        $envSetup = "call `"$vs\VC\Auxiliary\Build\$vcvars`" >nul"
        & $env:ComSpec /d /c "$envSetup && $cl StartupCleanup.cpp Uninstall.cpp InstallFolder.cpp advapi32.lib $libs /link /Brepro"
        if ($LASTEXITCODE) { throw 'Building the installer actions failed.' }
        & $env:ComSpec /d /c "$envSetup && rc /nologo Setup.rc && $cl Setup.cpp SetupWindow.cpp $setup /link /Brepro /out:TypeThatSetup.dll"
        if ($LASTEXITCODE) { throw 'Building the embedded setup window failed.' }
        if ($TestSetup) {
            & $env:ComSpec /d /c "$envSetup && cl /nologo /std:c++17 /W4 /WX /MT /EHsc `"$root\tests\Packaging\SetupTests.cpp`" Setup.obj SetupWindow.obj $setup && SetupTests.exe"
            if ($LASTEXITCODE) { throw 'The embedded setup checks failed.' }
        }
        if ($Architecture -eq 'arm64') {
            # Windows Installer runs all 64-bit custom actions in one process, even when an x64 and an ARM64 package replace
            # each other, and neither can load the other's code there. 32-bit actions get their own process.
            $exports = 'CancelSetup', 'CloseTypeThat', 'FindInstallation', 'RemoveStartup', 'RequireClosed', 'ValidateFolder' |
                ForEach-Object { "/export:$_=_$_@4" }
            & $env:ComSpec /d /c "call `"$vs\VC\Auxiliary\Build\vcvarsamd64_x86.bat`" >nul && $cl StartupCleanup.cpp Uninstall.cpp InstallFolder.cpp advapi32.lib $libs /link /Brepro $exports"
            if ($LASTEXITCODE) { throw 'Building the ARM64 installer actions failed.' }
        }
    }
    finally { Pop-Location }
}

function Collect-PackageInputs($assetsFile, $publish, $packageFiles) {
    $licenses = Join-Path $publish 'licenses'
    $assets = Get-Content -LiteralPath $assetsFile -Raw | ConvertFrom-Json -AsHashtable
    $packages = $assets.libraries.Values | Where-Object type -eq 'package'
    $deps = Get-Content -LiteralPath "$publish\TypeThat.deps.json" -Raw | ConvertFrom-Json -AsHashtable
    $packs = $deps.libraries.Keys -match '^runtimepack\.' -replace '^runtimepack\.'
    foreach ($package in @($packages) + @($packs)) {
        $path = if ($package -is [string]) { $package } else { $package.path }
        $source = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ $path } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
        if (!$source) { throw "Cannot locate restored package $path for notices." }
        # Runtime packs list their files separately from the NuGet assets file.
        $files = if ($package -is [string]) {
            ([xml](Get-Content -LiteralPath "$source\data\RuntimeList.xml" -Raw)).FileList.File.Path
        } else { $package.files }
        foreach ($file in $files) {
            $name = [IO.Path]::GetFileName($file)
            if (!$packageFiles.ContainsKey($name)) { $packageFiles[$name] = @() }
            $packageFiles[$name] += Join-Path $source $file
        }
        $notices = Get-ChildItem -LiteralPath $source -File |
            Where-Object Name -Match '^(licen[cs]e|notice|third[-.]?party[-.]?notices)(\..+)?$'
        if ($notices) {
            $folder = New-Item -ItemType Directory -Path (Join-Path $licenses ($path -replace '/', '-'))
            $notices | Copy-Item -Destination $folder
        }
    }
}

# x64 and ARM64 share their other files. Windows keeps a shared component's old files when one replaces the other,
# so the ARM64 package removes what only x64 has, and gives what only ARM64 has separate components.
$x64Only = 'D3DCompiler_47_cor3.dll', 'Microsoft.DiaSymReader.Native.amd64.dll', 'Microsoft.Windows.Workloads.Resources_ec.dll',
    'mscordaccore_amd64_*.dll', 'workloads.365.json', 'workloads.lnl.json', 'workloads.stx.json'
$arm64Only = 'Microsoft.DiaSymReader.Native.arm64.dll', 'mscordaccore_arm64_*.dll'

function Get-PayloadGuid([string] $name) {
    [guid]::new([byte[]][Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("TypeThat:$name"))[0..15])
}

# WiX's Files wildcard creates file key paths. Per-user components instead need
# a stable HKCU key path and removal of each directory when it becomes empty.
function Write-Payload([string] $directory) {
    $relative = [IO.Path]::GetRelativePath($publish, $directory)
    $guid = Get-PayloadGuid $relative
    $id = 'Dir' + $guid.ToString('N')
    if ($relative -ne '.') {
        $name = [Security.SecurityElement]::Escape([IO.Path]::GetFileName($directory))
        "<Directory Id=`"$id`" Name=`"$name`">"
    }
    @"
    <Component Id="$id" Guid="$guid" Feature="Application">
      <RegistryValue Root="HKCU" Key="Software\TypeThat\Installer" Name="$id" Type="integer" Value="1" KeyPath="yes" />
      <RemoveFolder Id="$id" On="uninstall" />
"@
    $separate = @()
    if ($Architecture -eq 'arm64' -and $relative -eq '.') {
        foreach ($index in 0..($x64Only.Count - 1)) { "<RemoveFile Id=`"X64Only$index`" Name=`"$($x64Only[$index])`" On=`"install`" />" }
        $separate = $arm64Only
    }
    $own = @{}
    $items = Get-ChildItem -LiteralPath $directory -Force
    foreach ($item in $items) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint -or
            $item.Name -match '^(library[.]|(settings|picker)[.]json$)|[.](LocalData|log|pdb|typethat)$') {
            throw 'Unexpected link, local data or debug file in the publish directory.'
        }
        if (!$item.PSIsContainer) {
            $path = [IO.Path]::GetRelativePath($publish, $item.FullName)
            if ($item.Extension -in '.dll', '.exe', '.winmd', '.mui', '.pri' -and $path -notin $appBinaries) {
                # Several architectures and locales can share a filename. Require matching bytes too.
                if (!$packageHashes.ContainsKey($item.Name) -and $packageFiles.ContainsKey($item.Name)) {
                    $packageHashes[$item.Name] = (Get-FileHash -LiteralPath $packageFiles[$item.Name]).Hash
                }
                if ((Get-FileHash -LiteralPath $item.FullName).Hash -notin $packageHashes[$item.Name]) {
                    throw 'Unexpected binary outside the app and its restored dependencies.'
                }
            }
            $source = [Security.SecurityElement]::Escape($path)
            $fileId = if ($path -ceq 'TypeThat.exe') { ' Id="TypeThatExe"' }
            $file = "<File$fileId Source=`"`$(PublishDir)\$source`" />"
            if ($separate | Where-Object { $item.Name -like $_ }) { $own += @{ $path = $file } } else { $file }
        }
    }
    '</Component>'
    foreach ($path in $own.Keys) {
        $guid = Get-PayloadGuid $path
        $id = 'File' + $guid.ToString('N')
        "<Component Id=`"$id`" Guid=`"$guid`" Feature=`"Application`">"
        "<RegistryValue Root=`"HKCU`" Key=`"Software\TypeThat\Installer`" Name=`"$id`" Type=`"integer`" Value=`"1`" KeyPath=`"yes`" />$($own[$path])</Component>"
    }
    foreach ($child in $items | Where-Object PSIsContainer) { Write-Payload $child.FullName }
    if ($relative -ne '.') { '</Directory>' }
}

function Set-WinUILanguageMetadata([string] $msi) {
    # WiX harvests the resource LANGIDs, but ICE03 rejects gd-GB, mi-NZ and ug-CN.
    # Leave MSI Language unspecified (not neutral) for these versioned satellites only.
    $database = (New-Object -ComObject WindowsInstaller.Installer).OpenDatabase($msi, 1)
    $view = $database.OpenView('SELECT `File`, `FileName`, `Language`, `Version` FROM `File`')
    try {
        [void]$view.Execute()
        while ($row = $view.Fetch()) {
            if ($row.StringData(3) -in '1169','1153','1152' -and $row.StringData(4) -and
                ($row.StringData(2) -split '\|')[-1] -in 'Microsoft.UI.Xaml.dll.mui','Microsoft.UI.Xaml.Phone.dll.mui') {
                $row.StringData(3) = ''
                [void]$view.Modify(2, $row)
            }
        }
        [void]$database.Commit()
    }
    finally {
        [void]$view.Close()
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($database)
    }
}

$stage = New-Item -ItemType Directory -Path (Join-Path $output ([IO.Path]::GetRandomFileName()))
$publish = Join-Path $stage 'publish'
try {
    $options = @("-p:Platform=$Architecture", '-p:WindowsPackageType=None', '-p:WindowsAppSDKSelfContained=true',
        '-p:PublishSingleFile=false', '-p:DebugType=None', '-p:DebugSymbols=false')
    dotnet publish $project -c Release -r "win-$Architecture" --self-contained true @options -o $publish
    if ($LASTEXITCODE) { throw 'TypeThat publish failed.' }
    $metadata = dotnet msbuild $project -nologo @options -p:Configuration=Release "-p:RuntimeIdentifier=win-$Architecture" `
        -getProperty:ProjectAssetsFile,Version
    if ($LASTEXITCODE) { throw 'Cannot read TypeThat project metadata.' }
    $properties = ($metadata | ConvertFrom-Json).Properties
    $version = $properties.Version
    $exe = Get-Item -LiteralPath "$publish\TypeThat.exe"
    if ($version -notmatch '^\d+\.\d+\.\d+$' -or $exe.VersionInfo.ProductVersion.Split('+')[0] -ne $version) {
        throw 'The project and executable must have the same three-part release version.'
    }
    $reader = [System.Reflection.PortableExecutable.PEReader]::new($exe.OpenRead())
    try {
        $machine = if ($Architecture -eq 'arm64') { 'Arm64' } else { 'Amd64' }
        if ($reader.PEHeaders.CoffHeader.Machine -ne $machine) { throw "Expected a win-$Architecture app host." }
    }
    finally { $reader.Dispose() }
    # Compiler-embedded paths, such as caller file paths in log calls, must not carry the build folder.
    $needles = @($root, $env:USERPROFILE) | Where-Object { $_ } | ForEach-Object {
        [Text.Encoding]::Latin1.GetString([Text.Encoding]::UTF8.GetBytes($_))
        [Text.Encoding]::Latin1.GetString([Text.Encoding]::Unicode.GetBytes($_))
    }
    foreach ($binary in Get-ChildItem -LiteralPath $publish -Filter 'TypeThat*' -File) {
        $text = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($binary.FullName))
        foreach ($needle in $needles) {
            if ($text.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw "$($binary.Name) contains a local build path." }
        }
    }
    $appBinaries = 'TypeThat.exe', 'TypeThat.dll', 'TypeThat.Core.dll', 'TypeThat.Data.dll', 'TypeThat.Windows.dll', 'TypeThat.pri'
    foreach ($file in $appBinaries + @('coreclr.dll', 'hostfxr.dll', 'Microsoft.UI.Xaml.dll', 'Microsoft.WindowsAppRuntime.dll')) {
        if (!(Test-Path -LiteralPath "$publish\$file" -PathType Leaf)) { throw "Missing published file: $file" }
    }
    $content = @{
        'Docs\guide.html' = 'docs\help\guide.html'
        'Assets\TypeThat.ico' = 'src\TypeThat.App\Assets\TypeThat.ico'
        'Assets\TypeThat.png' = 'src\TypeThat.App\Assets\TypeThat.png'
        'Assets\TypeThatTray.ico' = 'src\TypeThat.App\Assets\TypeThatTray.ico'
        'licenses\LICENSE' = 'LICENSE'
        'licenses\Microsoft-MIT.txt' = 'licenses\Microsoft-MIT.txt'
    }
    foreach ($file in $content.Keys) {
        if (!(Test-Path -LiteralPath "$publish\$file" -PathType Leaf)) { throw "Missing published file: $file" }
        if ((Get-FileHash -LiteralPath "$publish\$file").Hash -ne
            (Get-FileHash -LiteralPath (Join-Path $root $content[$file])).Hash) { throw "Published file differs from source: $file" }
    }
    $packageFiles = @{}
    $packageHashes = @{}
    Collect-PackageInputs $properties.ProjectAssetsFile $publish $packageFiles
    @(
        '<Include xmlns="http://wixtoolset.org/schemas/v4/wxs">'
        Write-Payload $publish
        '</Include>'
    ) | Set-Content -LiteralPath "$stage\Payload.wxi" -Encoding utf8

    $longestFile = (Get-ChildItem -LiteralPath $publish -Recurse -File -Force |
        ForEach-Object { [IO.Path]::GetRelativePath($publish, $_.FullName).Length } | Measure-Object -Maximum).Maximum
    $notices = foreach ($notice in 'LICENSE', 'Microsoft-MIT.txt') {
        (Get-Content -LiteralPath "$publish\licenses\$notice" -Raw).Trim().Replace('\', '\\').Replace('{', '\{').Replace('}', '\}') -replace '\r?\n', '\par '
    }
    ('{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\fs21 ' + ($notices -join '\par\par ') + '}') |
        Set-Content -LiteralPath "$stage\Notices.rtf" -Encoding ascii
    Build-InstallerActions
    if ($Sign) {
        $binaries = @(Get-ReleaseBinaries -Publish $publish -Stage $stage.FullName)
        Invoke-ReleaseSigning -Path $binaries
    }
    $name = "TypeThat-$version-win-$Architecture.msi"
    & $Wix build "$PSScriptRoot\TypeThat.wxs" -arch $Architecture -d "Version=$version" -d "PublishDir=$publish" `
        -d "Cleanup=$stage\StartupCleanup.dll" -d "Setup=$stage\TypeThatSetup.dll" -d "LongestFile=$longestFile" `
        -i $stage -pdbtype none -out "$stage\$name"
    if ($LASTEXITCODE) { throw 'WiX compilation failed.' }
    Set-WinUILanguageMetadata "$stage\$name"
    & $Wix msi validate "$stage\$name"
    if ($LASTEXITCODE) { throw 'Windows Installer validation failed.' }
    if ($Sign) { Invoke-ReleaseSigning -Path "$stage\$name" }
    Move-Item -LiteralPath "$stage\$name" -Destination "$output\$name" -Force
    if ($Sign) { Write-ReleaseHashes -Binaries $binaries -Msi "$output\$name" }
    Get-FileHash -LiteralPath "$output\$name" -Algorithm SHA256
}
finally {
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}
